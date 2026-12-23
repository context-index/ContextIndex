// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics;
using ContextIndex.Media.Analysis;
using ContextIndex.Media.Catalog;
using ContextIndex.Media.Catalog.Viewer;
using ContextIndex.Media.Infrastructure;
using ContextIndex.Media.Translations;
using Microsoft.Data.Sqlite;

namespace ContextIndex.Media.Cli;

/// <summary>
/// <c>media catalog view</c>: the read-only catalog viewer (tools/media/README.md, "Catalog viewer"). Serves the page on
/// <c>http://127.0.0.1:&lt;port&gt;/</c> until stopped, or writes a self-contained HTML report with <c>--out</c>.
/// </summary>
public sealed partial class MediaCli
{
    public const int DefaultViewerPort = 5317;

    /// <summary>Set by tests: called with the running server instead of waiting for Ctrl+C.</summary>
    internal Action<CatalogViewServer>? ViewerStarted { get; init; }

    private int CatalogView()
    {
        var outFile = Value("--out") is { } o ? Path.GetFullPath(o) : null;
        if (outFile is not null)
        {
            var imageDir = ImageDirectory();
            var imageBase = imageDir is null ? null : RelativeUrl(Path.GetDirectoryName(outFile)!, imageDir);
            var data = LoadViewData(imageBase);
            WriteText(outFile, CatalogViewPage.Render(data, served: false));
            output($"written {outFile} ({(new FileInfo(outFile).Length / 1024).ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} KB; {Describe(data)}){(imageDir is null ? "; no screenshot images (--images <clone of the images repository>)" : "; images from " + imageDir)}");
            return 0;
        }

        var (images, imagesFrom) = ImageSource();
        using var _ = images as IDisposable;
        var port = Value("--port") is { } p ? int.Parse(p, System.Globalization.CultureInfo.InvariantCulture) : DefaultViewerPort;
        var database = File.Exists(DatabasePath) ? DatabasePath : null;
        var loaded = (Data: LoadViewData(images is null ? null : CatalogViewServer.ImagePrefix), Stamp: Stamp(database));
        var gate = new object();
        CatalogViewData Current()
        {
            lock (gate)
            {
                // A rebuilt database (media catalog build, sync) shows on the next page load.
                var stamp = Stamp(database);
                if (stamp != loaded.Stamp) loaded = (LoadViewData(images is null ? null : CatalogViewServer.ImagePrefix), stamp);
                return loaded.Data;
            }
        }
        using var server = new CatalogViewServer(Current, images is null ? null : images.ReadBytes, port);
        server.Start();
        output($"catalog viewer: {server.Address} ({Describe(loaded.Data)}; images: {imagesFrom}). Read only; Ctrl+C stops it.");
        if (Has("--open")) Process.Start(new ProcessStartInfo(server.Address.ToString()) { UseShellExecute = true });
        if (ViewerStarted is not null)
        {
            ViewerStarted(server);
            return 0;
        }
        using var stopped = new ManualResetEventSlim();
        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            stopped.Set();
        };
        stopped.Wait();
        return 0;
    }

    private static DateTime? Stamp(string? database) => database is null ? null : File.GetLastWriteTimeUtc(database);

    private static string Describe(CatalogViewData data)
    {
        var s = data.Summary;
        return $"{s["features"]} features, {data.Core["assets"]!.AsArray().Count} assets, {s["flags"]!["open"]} open flags, {s["translations"]!["keys"]} UI strings";
    }

    /// <summary>The viewer's data: the committed database (read only), or one built in memory from the text when there is none.</summary>
    private CatalogViewData LoadViewData(string? imageBase)
    {
        var files = new WorkingTreeFiles(root);
        SqliteConnection connection;
        string source;
        if (File.Exists(DatabasePath))
        {
            connection = CatalogViewData.OpenReadOnly(DatabasePath);
            source = Rel(DatabasePath);
        }
        else
        {
            connection = CatalogStore.Open(null);
            CatalogStore.Build(connection, CatalogSet.Load(root, config));
            source = Rel(DatabasePath) + " (missing: built in memory from the text)";
        }
        using (connection)
        {
            return CatalogViewData.Load(connection, new CatalogViewExtras
            {
                UiIds = CatalogCoverage.UiIdsInMarkup(files, config),
                Strings = Has("--no-strings") ? null : new ResourceStrings(files, config, LanguageCatalog.Discover(files, config)),
                Commit = Git.CurrentCommit(root),
                ImageBase = imageBase,
                Source = source,
            });
        }
    }

    /// <summary>A folder with the screenshot images (<c>img/docs/…</c>): <c>--images</c>, else the checkout regenerate writes to.</summary>
    private string? ImageDirectory()
    {
        if (Value("--images") is { } dir) return Directory.Exists(dir) ? Path.GetFullPath(dir) : throw new ArgumentException($"--images {dir}: no such folder");
        var checkout = Path.Combine(root, config.Screenshots.Checkout);
        return Directory.Exists(Path.Combine(checkout, "img")) ? checkout : null;
    }

    /// <summary>
    /// Where the served viewer reads screenshot images: <c>--images &lt;dir&gt;</c>, <c>--images-ref &lt;rev&gt;</c> (a revision of the
    /// clone <c>docs-site/screenshots</c>, read with Git), or the files of that clone.
    /// </summary>
    private (IRepoFiles? Files, string Description) ImageSource()
    {
        if (Value("--images-ref") is { } rev)
        {
            var clone = Path.Combine(root, config.Screenshots.Checkout);
            return Git.IsCheckout(clone) ? (new GitTreeFiles(clone, rev), "git " + rev)
                : throw new ArgumentException($"--images-ref {rev}: {clone} is not a clone of {config.Screenshots.Repository} (npm run fetch-screenshots in docs-site/)");
        }
        if (ImageDirectory() is { } dir) return (new WorkingTreeFiles(dir), dir);
        if (Has("--no-images")) return (null, "none");
        return (null, $"none (no {config.Screenshots.Checkout}: npm run fetch-screenshots in docs-site/)");
    }

    /// <summary>A relative URL from a folder to another (forward slashes, each segment escaped), ending with a slash.</summary>
    internal static string RelativeUrl(string from, string to)
    {
        var relative = Path.GetRelativePath(from, to);
        if (Path.IsPathRooted(relative)) return new Uri(Path.GetFullPath(to) + Path.DirectorySeparatorChar).AbsoluteUri;
        var segments = relative.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries).Where(s => s != ".").Select(Uri.EscapeDataString);
        var joined = string.Join('/', segments);
        return joined.Length == 0 ? "" : joined + "/";
    }
}
