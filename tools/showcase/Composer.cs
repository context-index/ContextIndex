// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Showcase;

public static class Composer
{
    public const string Origin = "http://showcase.local";

    public static Task ServeAsync(IBrowserContext context, IReadOnlyDictionary<string, string> roots) =>
        context.RouteAsync(Origin + "/**", async route =>
        {
            var path = Uri.UnescapeDataString(new Uri(route.Request.Url).AbsolutePath).TrimStart('/');
            var slash = path.IndexOf('/');
            if (slash < 0 || !roots.TryGetValue(path[..slash], out var root)) { await route.FulfillAsync(new() { Status = 404 }); return; }
            var file = Path.GetFullPath(Path.Combine(root, path[(slash + 1)..]));
            if (!file.StartsWith(Path.GetFullPath(root), StringComparison.OrdinalIgnoreCase) || !File.Exists(file))
            {
                await route.FulfillAsync(new() { Status = 404 });
                return;
            }
            await route.FulfillAsync(new() { Status = 200, Path = file, ContentType = ContentType(file) });
        });

    private static string ContentType(string file) => Path.GetExtension(file).ToLowerInvariant() switch
    {
        ".html" => "text/html; charset=utf-8",
        ".css" => "text/css; charset=utf-8",
        ".js" => "text/javascript; charset=utf-8",
        ".json" => "application/json",
        ".png" => "image/png",
        ".svg" => "image/svg+xml",
        ".woff2" => "font/woff2",
        _ => "application/octet-stream",
    };
}
