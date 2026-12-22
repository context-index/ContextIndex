// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
namespace ContextIndex.Showcase.Docs;

/// <summary>
/// The local paths of the documentation screenshots. The data directories of the hosts (<c>&lt;work&gt;/data</c>,
/// <c>&lt;work&gt;/data-admin</c>, <c>&lt;work&gt;/data-setup</c>, ...) and the clones of the example projects (<c>&lt;work&gt;/repos</c>)
/// lie in the work folder, usually under the user profile. Every capture (<see cref="DocsShots"/>) replaces them in the page's text,
/// field values and tooltips with <see cref="DataDirectory"/> and <see cref="SourcesRoot"/> before it is taken, in every step, so
/// the screenshots show the same neutral paths whatever machine and work folder generated them. Source files of the checkout in a stack
/// trace (an error entry of the logs) are shown as a release build with deterministic source paths shows them (<see cref="BuildRoot"/>).
/// The model cache (<c>--cache</c>, often outside the work folder and shared by several runs) is shown as the data directory's
/// <c>chat-models</c> and <c>models</c> folders, where an installation keeps them (a log entry of a model that failed to load names it).
/// The hardware UUID of a graphics card (the acceleration card prints it below the card's name) identifies one physical card for good: every
/// capture shows its digits as zeros.
/// </summary>
public sealed class ShownPaths(string workDirectory, string? repositoryRoot = null, string? cacheDirectory = null)
{
    /// <summary>The data directory as the screenshots show it.</summary>
    public const string DataDirectory = @"E:\ContextIndex\data";

    /// <summary>The folder of the example projects' clones as the screenshots show it.</summary>
    public const string SourcesRoot = @"E:\src";

    /// <summary>The checkout's path in stack traces as a release build shows it: <c>/_/src/ContextIndex.Mcp/KnowledgeTools.cs</c>.</summary>
    public const string BuildRoot = "/_";

    /// <summary>
    /// Replaces the local paths and the hardware UUIDs in the page (texts, field values, placeholders and tooltips).
    /// Both slash forms and any letter case are matched; a data directory is matched with its suffix (<c>data-admin</c>), the rest of a path (<c>\gin\docs</c>) is kept.
    /// </summary>
    public Task ApplyAsync(IPage page) => page.EvaluateAsync("""
        ([work, data, sources, checkout, build, aliases, cache]) => {
            const esc = s => s.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
            const pathOf = p => p.replace(/[\\/]+$/, '').split(/[\\/]/).map(esc).join('[\\\\/]');
            const root = pathOf(work);
            const rules = [
                [new RegExp(root + '[\\\\/]data(?:-[A-Za-z0-9]+)*(?![\\w-])', 'gi'), () => data],
                [new RegExp(root + '[\\\\/]repos(?![\\w-])', 'gi'), () => sources],
            ];
            // The model cache: its chat-models and models folders as the data directory's.
            if (cache) rules.unshift([new RegExp(pathOf(cache) + '(?![\\w-])', 'gi'), () => data]);
            // A source file of the checkout (a stack trace): /_ and the rest of its path with forward slashes.
            if (checkout) rules.push([new RegExp(pathOf(checkout) + '((?:[\\\\/][^\\s\\\\/:"\']+)*)', 'gi'), (_, rest) => build + rest.replace(/\\/g, '/')]);
            // Run-specific texts shown as their usual form (a fallback port, a role name with the run's suffix): longest first.
            for (const [from, to] of aliases) rules.push([new RegExp(esc(from), 'g'), () => to]);
            // The UUID of a graphics card (uuid:<32 hex digits>, the driver's GPU-<uuid>): zeros, the same length and dashes. One that only
            // holds the PCI bus number (AMD: 00000000bb0000000000000000000000) names no card and stays, so two cards keep two ids.
            rules.push([/\b(uuid:|nvidia:(?:GPU-)?|GPU-|MIG-)([0-9a-f]{8}(-?)[0-9a-f]{4}\3[0-9a-f]{4}\3[0-9a-f]{4}\3[0-9a-f]{12})(?![0-9a-f-])/gi,
                (all, kind, id) => /^0{8}[0-9a-f]{2}0{22}$/i.test(id) ? all : kind + id.replace(/[0-9a-f]/gi, '0')]);
            const swap = t => { for (const [from, to] of rules) t = t.replace(from, to); return t; };
            const walker = document.createTreeWalker(document.body, NodeFilter.SHOW_TEXT);
            while (walker.nextNode()) {
                const n = walker.currentNode;
                const s = swap(n.textContent);
                if (s !== n.textContent) n.textContent = s;
            }
            for (const i of document.querySelectorAll('input, textarea')) { const s = swap(i.value); if (s !== i.value) i.value = s; }
            for (const e of document.querySelectorAll('[title]')) { const s = swap(e.title); if (s !== e.title) e.title = s; }
            for (const e of document.querySelectorAll('[placeholder]')) {
                const p = e.getAttribute('placeholder'), s = swap(p);
                if (s !== p) e.setAttribute('placeholder', s);
            }
        }
        """, new object[]
        {
            Path.GetFullPath(workDirectory), DataDirectory, SourcesRoot, repositoryRoot is null ? "" : Path.GetFullPath(repositoryRoot), BuildRoot,
            aliases.OrderByDescending(a => a.Key.Length).Select(a => new[] { a.Key, a.Value }).ToArray(),
            cacheDirectory is null ? "" : Path.GetFullPath(cacheDirectory),
        });

    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> aliases = new(StringComparer.Ordinal);

    /// <summary>
    /// Shows a text of this run as its usual form in every later capture: things that differ only because several generator processes
    /// run at once (the OTLP receiver on another port than 4317, the temporary PostgreSQL roles with the run's suffix). <see cref="Hide"/>
    /// ends it.
    /// </summary>
    public void ShowAs(string actual, string shown)
    {
        if (actual != shown) aliases[actual] = shown;
    }

    public void Hide(string actual) => aliases.TryRemove(actual, out _);

    /// <summary>
    /// A short suffix of this generator run, the same for every run in the same work folder: names on shared servers (PostgreSQL roles)
    /// that must not collide with a generator running at the same time in another work folder.
    /// </summary>
    public static string RunSuffix(string workDirectory) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Path.GetFullPath(workDirectory).ToLowerInvariant())))[..6].ToLowerInvariant();
}
