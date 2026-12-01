// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Runtime.CompilerServices;
using ContextIndex.Core.Projects;
using ContextIndex.Infrastructure.Git;
using ContextIndex.Modules.Knowledge;
using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

#pragma warning disable MCP9005 // Roots are supported by clients negotiating the 2025 MCP protocol.
namespace ContextIndex.Mcp;

internal sealed class CitationRoots
{
    private static readonly ConditionalWeakTable<ClientCapabilities, CitationRoots> Sessions = new();
    private readonly SemaphoreSlim gate = new(1);
    private IList<Root>? roots;
    private int generation;
    private int loadedGeneration = -1;

    private CitationRoots(McpServer server)
    {
        server.RegisterNotificationHandler("notifications/roots/list_changed", (_, _) =>
        {
            Interlocked.Increment(ref this.generation);
            return ValueTask.CompletedTask;
        });
    }

    internal static async Task<IList<Root>> ListAsync(McpServer server, CancellationToken ct)
    {
        if (server.ClientCapabilities is not { Roots: not null } capabilities) return [];
        // Register a single notification handler even when concurrent tools first request roots.
        CitationRoots cache;
        // The SDK wraps McpServer for each POST but keeps the initialized client's capabilities for the session.
        lock (Sessions) cache = Sessions.GetValue(capabilities, _ => new CitationRoots(server));
        await cache.gate.WaitAsync(ct);
        try
        {
            var version = Volatile.Read(ref cache.generation);
            if (cache.roots is null || version != cache.loadedGeneration)
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(4));
                try
                {
                    cache.roots = (await server.RequestRootsAsync(new(), timeout.Token)).Roots;
                    cache.loadedGeneration = version;
                }
                catch (Exception ex) when (ex is McpException or IOException or InvalidOperationException || ex is OperationCanceledException && !ct.IsCancellationRequested)
                {
                    return [];
                }
            }
            return cache.roots;
        }
        finally { cache.gate.Release(); }
    }

    internal static (Uri Root, string Relative)? Match(IList<Root> roots, SourceFolder folder, string path, bool local, IndexedRepository? repository = null)
    {
        if (!CitationFormatter.IsRelativePath(path)) return null;
        var sourcePath = folder.Path.Replace('\\', '/').TrimEnd('/');
        var remote = repository?.OriginKey ?? IndexedRepository.Origin(folder.RemoteUrl);
        var candidates = new List<(int Rank, Uri Root, string Relative)>();
        foreach (var root in roots)
        {
            if (!Uri.TryCreate(root.Uri, UriKind.Absolute, out var uri) || !uri.IsFile || uri.Fragment.Length != 0 ||
                uri.Query.Length != 0 || uri.UserInfo.Length != 0) continue;
            var absolute = Uri.UnescapeDataString(uri.AbsolutePath).TrimEnd('/');
            if (absolute.Length > 2 && absolute[0] == '/' && absolute[2] == ':') absolute = absolute[1..];
            if (!string.IsNullOrEmpty(uri.Host)) absolute = "//" + uri.Host + absolute;
            var comparison = absolute.StartsWith("//") || (absolute.Length > 1 && absolute[1] == ':')
                ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            var relative = path;
            int rank;
            if (absolute.Length > 0 && (sourcePath.Equals(absolute, comparison) || sourcePath.StartsWith(absolute + "/", comparison)))
            {
                var sub = sourcePath[absolute.Length..].TrimStart('/');
                if (sub.Length > 0) relative = sub + "/" + path;
                rank = 3;
            }
            else
            {
                var gitRemote = local ? CitationCheckout.Origin(uri) : IndexedRepository.Origin(root.Meta?["contextindex/gitRemote"]?.ToString());
                var prefix = repository?.Prefix;
                if (!string.IsNullOrEmpty(prefix)) relative = prefix + "/" + path;
                if (remote is not null && gitRemote is not null)
                {
                    if (gitRemote != remote) continue;
                    rank = 2;
                }
                else
                {
                    var leaf = absolute.Split('/').Last();
                    var expected = repository?.Name ?? (folder.RemoteUrl?.TrimEnd('/').Split('/', ':').Last() ?? sourcePath.Split('/').Last());
                    if (expected.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) expected = expected[..^4];
                    if (leaf.Length == 0 || !leaf.Equals(expected, comparison)) continue;
                    rank = 1;
                }
            }
            if (CitationFormatter.IsRelativePath(relative)) candidates.Add((rank, uri, relative));
        }
        if (candidates.Count == 0) return null;
        var highestRank = candidates.Max(candidate => candidate.Rank);
        var best = candidates.Where(candidate => candidate.Rank == highestRank).Distinct().ToArray();
        return best.Length == 1 ? (best[0].Root, best[0].Relative) : null;
    }

    internal static string FileUri(Uri root, string relative) =>
        (root.AbsoluteUri.EndsWith('/') ? root.AbsoluteUri : root.AbsoluteUri + "/") + CitationFormatter.EscapePath(relative);
}
