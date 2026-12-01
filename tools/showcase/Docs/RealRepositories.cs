// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Diagnostics;
using ContextIndex.Core.Projects;

namespace ContextIndex.Showcase.Docs;

/// <summary>A source folder of an example project, relative to the repository root.</summary>
public sealed record RealFolder(string Name, string Path, SourceKind Kind);

/// <summary>
/// A public project indexed for the documentation screenshots, pinned to a tag and its commit. The owner approved this list; the
/// documentation names each project with its license and link (docs-site/docs/about/example-projects.md) and states that there is no
/// affiliation. Never replace them with invented names.
/// </summary>
public sealed record RealRepository(
    string Id, string Name, string Url, string Ref, string Commit, string License, string Description, IReadOnlyList<RealFolder> Folders);

/// <summary>The example projects of the documentation: shallow clones at pinned refs, verified by commit.</summary>
public static class RealRepositories
{
    public static readonly IReadOnlyList<RealRepository> All =
    [
        new("eshop", "eShop", "https://github.com/dotnet/eShop", "main", "ab10e4c68fd26369578ebfb3fd1ccf3b867d0444", "MIT",
            "Reference .NET application of an online shop, built on .NET Aspire with microservices.",
            [new("code", ".", SourceKind.Code)]),
        new("openiddict-core", "OpenIddict", "https://github.com/openiddict/openiddict-core", "7.9.0", "31893c74ca8d216a380de954171a3795f955dc96", "Apache-2.0",
            "OpenID Connect server and client stack for ASP.NET Core.",
            [new("code", "src", SourceKind.Code)]),
        new("mudblazor", "MudBlazor", "https://github.com/MudBlazor/MudBlazor", "v9.14.0", "b8eb95bf45fc34b24714e6d46a8a6bbd3696053e", "MIT",
            "Material Design component library for Blazor.",
            [new("code", "src/MudBlazor", SourceKind.Code)]),
        new("spring-petclinic", "Spring PetClinic", "https://github.com/spring-projects/spring-petclinic", "main", "500158f732419217507c7656904b8e6aa1bcc0d6", "Apache-2.0",
            "Sample Spring Boot application of a veterinary clinic.",
            [new("code", ".", SourceKind.Code)]),
        new("fastapi", "FastAPI", "https://github.com/fastapi/fastapi", "0.165.0", "05e6df7e906c3decba377c37548019973f40bf15", "MIT",
            "Python web framework for building APIs with type hints.",
            [new("code", "fastapi", SourceKind.Code), new("docs", "docs/en/docs", SourceKind.Documentation)]),
        new("gin", "Gin", "https://github.com/gin-gonic/gin", "v1.12.0", "73726dc606796a025971fe451f0aa6f1b9b847f6", "MIT",
            "HTTP web framework written in Go.",
            [new("code", ".", SourceKind.Code)]),
    ];

    /// <summary>Clones every repository (depth 1) into <paramref name="root"/> unless it is there at the pinned commit.</summary>
    public static void EnsureCloned(string root, Action<string> log)
    {
        Directory.CreateDirectory(root);
        foreach (var repo in All)
        {
            var path = Path.Combine(root, repo.Id);
            if (Directory.Exists(Path.Combine(path, ".git")) && Head(path) == repo.Commit)
            {
                log($"  {repo.Name}: {repo.Ref} ({repo.Commit[..12]}) present");
                continue;
            }
            if (Directory.Exists(path)) DemoSeeder.DeleteDirectory(path);
            log($"  {repo.Name}: cloning {repo.Url} at {repo.Ref} (depth 1)");
            Directory.CreateDirectory(path);
            Git(path, "init", "-q");
            Git(path, "remote", "add", "origin", repo.Url + ".git");
            // Fetch the pinned commit itself: a moving branch (main) cannot change the screenshots.
            Git(path, "-c", "protocol.version=2", "fetch", "-q", "--depth", "1", "origin", repo.Commit);
            Git(path, "-c", "advice.detachedHead=false", "checkout", "-q", "FETCH_HEAD");
            var head = Head(path);
            if (head != repo.Commit) throw new InvalidOperationException($"{repo.Name}: expected commit {repo.Commit}, got {head}.");
        }
    }

    public static Project ToProject(RealRepository repo, string root) => new()
    {
        Id = repo.Id,
        Name = repo.Name,
        Description = $"{repo.Description} Example project ({repo.License}, {repo.Url}); indexed for illustration.",
        IndexingMode = IndexingMode.Manual,
        Folders = repo.Folders.Select(f => new SourceFolder
        {
            Name = f.Name,
            Path = Path.GetFullPath(Path.Combine(root, repo.Id, f.Path)),
            Kind = f.Kind,
            GitMode = GitMode.Auto,
        }).ToList(),
    };

    private static string Head(string path) => Git(path, "rev-parse", "HEAD").Trim();

    private static string Git(string path, params string[] args)
    {
        var start = new ProcessStartInfo("git") { WorkingDirectory = path, RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var arg in args) start.ArgumentList.Add(arg);
        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0) throw new InvalidOperationException($"git {string.Join(' ', args)} failed in {path}: {error.Result}");
        return output;
    }
}
