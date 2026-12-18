// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Projects;

namespace ContextIndex.IntegrationTests;

/// <summary>
/// The server-side folder browser behind the Browse button and the host paths of folders mounted from the Docker host: folder names only,
/// nothing the source policy forbids, no way out of a starting folder through a link, "..", a network or a device path.
/// </summary>
public sealed class SourceFolderBrowserTests
{
    private static string NewTempDirectory(string name)
    {
        var path = Path.Combine(Path.GetTempPath(), "ci-browse-" + Guid.NewGuid().ToString("N")[..8], name);
        Directory.CreateDirectory(path);
        return path;
    }

    private static SourceFolderBrowser Browser(SourcePathPolicyOptions options) => new(new SourcePathPolicy(options));

    private static SourceFolderBrowser Central(params string[] roots) =>
        Browser(new SourcePathPolicyOptions { DeploymentMode = DeploymentMode.Central, AllowedSourceRoots = roots });

    [Fact]
    public void Lists_folder_names_only_never_files()
    {
        var root = NewTempDirectory("root");
        Directory.CreateDirectory(Path.Combine(root, "shop"));
        File.WriteAllText(Path.Combine(root, "secret.txt"), "never listed");
        var listing = Central(root).List(root);
        Assert.Null(listing.Problem);
        var entry = Assert.Single(listing.Folders);
        Assert.Equal("shop", entry.Name);
        Assert.Equal(Path.Combine(root, "shop"), entry.Path);
        Assert.True(entry.Selectable);
        Assert.True(listing.Selectable);
        Assert.Null(listing.Parent); // the starting folder itself: one level up are the starting folders
    }

    [Fact]
    public void Central_mode_starts_at_the_allowed_roots_and_refuses_everything_else()
    {
        var root = NewTempDirectory("allowed");
        var outside = NewTempDirectory("outside");
        Assert.Equal([root], Central(root).List(null).Folders.Select(f => f.Path));
        Assert.Equal(FolderBrowseProblem.NotAllowed, Central(root).List(outside).Problem);
        // Up from inside a root stops at the root.
        Directory.CreateDirectory(Path.Combine(root, "a", "b"));
        Assert.Equal(Path.Combine(root, "a"), Central(root).List(Path.Combine(root, "a", "b")).Parent);
        // Without roots a central server offers nothing.
        Assert.Empty(Central().List(null).Folders);
        Assert.Equal(FolderBrowseProblem.NotAllowed, Central().List(root).Problem);
    }

    [Theory]
    [InlineData("relative/path")]
    [InlineData("..")]
    [InlineData("\0")]
    public void Relative_paths_and_invalid_characters_are_refused(string path) =>
        Assert.Equal(FolderBrowseProblem.Invalid, Central(Path.GetTempPath()).List(path).Problem);

    [Fact]
    public void Dot_dot_segments_are_refused_even_when_they_stay_inside_the_root()
    {
        var root = NewTempDirectory("root");
        Directory.CreateDirectory(Path.Combine(root, "a"));
        var browser = Central(root);
        Assert.Equal(FolderBrowseProblem.Invalid, browser.List(root + Path.DirectorySeparatorChar + "a" + Path.DirectorySeparatorChar + "..").Problem);
        Assert.Equal(FolderBrowseProblem.Invalid, browser.List(Path.Combine(root, "..", Path.GetFileName(root))).Problem);
    }

    [Fact]
    public void Network_and_device_paths_are_refused_without_touching_them()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "UNC and device paths are Windows path syntax.");
        // A UNC root configured for indexing is never browsed (listing would make the server contact the host).
        var browser = Browser(new SourcePathPolicyOptions { AllowedSourceRoots = [@"\\fileserver.invalid\share"] });
        Assert.Empty(browser.List(null).Folders);
        Assert.Equal(FolderBrowseProblem.Invalid, browser.List(@"\\fileserver.invalid\share\docs").Problem);
        Assert.Equal(FolderBrowseProblem.Invalid, browser.List("//fileserver.invalid/share").Problem);
        Assert.Equal(FolderBrowseProblem.Invalid, browser.List(@"\\?\C:\Windows").Problem);
        Assert.Equal(FolderBrowseProblem.Invalid, browser.List(@"\\.\PhysicalDrive0").Problem);
        Assert.Equal(FolderBrowseProblem.Invalid, browser.List(@"C:\data:stream").Problem);
    }

    [Fact]
    public void A_link_out_of_the_starting_folder_is_hidden_and_cannot_be_listed()
    {
        var root = NewTempDirectory("root");
        var outside = NewTempDirectory("outside");
        Directory.CreateDirectory(Path.Combine(outside, "private"));
        var link = Path.Combine(root, "escape");
        SourcePolicyReportTests.CreateDirectoryLinkOrSkip(link, outside);
        Directory.CreateDirectory(Path.Combine(root, "inside"));
        var browser = Central(root);
        Assert.Equal(["inside"], browser.List(root).Folders.Select(f => f.Name));
        Assert.Equal(FolderBrowseProblem.NotAllowed, browser.List(link).Problem);
        Assert.Equal(FolderBrowseProblem.NotAllowed, browser.List(Path.Combine(link, "private")).Problem);
    }

    [Fact]
    public void A_link_inside_the_starting_folder_stays_usable()
    {
        var root = NewTempDirectory("root");
        var target = Directory.CreateDirectory(Path.Combine(root, "real")).FullName;
        var link = Path.Combine(root, "alias");
        SourcePolicyReportTests.CreateDirectoryLinkOrSkip(link, target);
        Assert.Contains("alias", Central(root).List(root).Folders.Select(f => f.Name));
        Assert.Null(Central(root).List(link).Problem);
    }

    [Fact]
    public void The_data_directory_and_protected_locations_are_never_listed_their_parents_are_not_selectable()
    {
        var parent = NewTempDirectory("parent");
        var data = Directory.CreateDirectory(Path.Combine(parent, "data")).FullName;
        Directory.CreateDirectory(Path.Combine(data, "keys"));
        var program = Directory.CreateDirectory(Path.Combine(parent, "program")).FullName;
        var backups = Directory.CreateDirectory(Path.Combine(parent, "backups")).FullName;
        Directory.CreateDirectory(Path.Combine(parent, "sources"));
        // A link to the data directory from a folder that may be indexed.
        SourcePolicyReportTests.CreateDirectoryLinkOrSkip(Path.Combine(parent, "sources", "keys-link"), data);
        var browser = Browser(new SourcePathPolicyOptions
        {
            DeploymentMode = DeploymentMode.Central, AllowedSourceRoots = [Path.GetDirectoryName(parent)!], DeniedPaths = [data], ProtectedPaths = [backups],
            ProtectedSubtrees = [program],
        });
        var listing = browser.List(parent);
        Assert.Null(listing.Problem);
        Assert.False(listing.Selectable); // an ancestor of the data directory: browsable, never selectable
        Assert.Equal(["sources"], listing.Folders.Select(f => f.Name));
        Assert.Equal(FolderBrowseProblem.NotAllowed, browser.List(data).Problem);
        Assert.Equal(FolderBrowseProblem.NotAllowed, browser.List(Path.Combine(data, "keys")).Problem);
        Assert.Equal(FolderBrowseProblem.NotAllowed, browser.List(program).Problem);
        Assert.Empty(browser.List(Path.Combine(parent, "sources")).Folders);
    }

    [Fact]
    public void A_folder_the_policy_rejects_is_listed_but_not_selectable()
    {
        var root = NewTempDirectory("root");
        var data = Directory.CreateDirectory(Path.Combine(root, "holder", "data")).FullName;
        var listing = Browser(new SourcePathPolicyOptions { DeploymentMode = DeploymentMode.Central, AllowedSourceRoots = [root], DeniedPaths = [data] }).List(root);
        var holder = Assert.Single(listing.Folders);
        Assert.Equal("holder", holder.Name);
        Assert.False(holder.Selectable);
    }

    [Fact]
    public void Local_mode_without_roots_starts_at_the_local_drives()
    {
        var roots = Browser(new SourcePathPolicyOptions()).List(null).Folders.Select(f => f.Path).ToList();
        if (OperatingSystem.IsWindows())
        {
            Assert.Contains(Path.GetPathRoot(Path.GetTempPath())!, roots, StringComparer.OrdinalIgnoreCase);
            Assert.All(roots, r => Assert.False(SourcePathPolicy.IsUnc(r)));
        }
        else Assert.Equal(["/"], roots);
    }

    [Fact]
    public void Host_folders_are_the_starting_folders_shown_with_their_host_paths()
    {
        var container = NewTempDirectory("sources-src");
        Directory.CreateDirectory(Path.Combine(container, "shop", "docs"));
        var policy = new SourcePathPolicy(new SourcePathPolicyOptions { HostFolders = [new HostFolder(@"D:\Users\me\src", container, PollForChanges: true)] });
        var browser = new SourceFolderBrowser(policy);
        var start = browser.List(null);
        Assert.True(start.HostFolders);
        var root = Assert.Single(start.Folders);
        Assert.Equal(container, root.Path);
        Assert.Equal(@"D:\Users\me\src", root.DisplayPath);

        // A host path (any case, either separator) is listed like its container path.
        var listing = browser.List("d:/users/me/src/shop");
        Assert.Null(listing.Problem);
        Assert.Equal(@"D:\Users\me\src\shop", listing.DisplayPath);
        var docs = Assert.Single(listing.Folders);
        Assert.Equal(@"D:\Users\me\src\shop\docs", docs.DisplayPath);
        Assert.Equal("docs", docs.Name);
        Assert.Equal(container, listing.Parent);
        Assert.True(policy.NeedsPolling(docs.Path));
        Assert.False(policy.NeedsPolling(Path.GetTempPath()));
    }

    [Fact]
    public void Host_paths_are_translated_to_container_paths_without_climbing_out()
    {
        var policy = new SourcePathPolicy(new SourcePathPolicyOptions
        {
            HostFolders = [new HostFolder(@"C:\Users\me\source", "/sources/source"), new HostFolder("/home/me/docs", "/sources/docs")],
        });
        Assert.Equal("/sources/source/shop/api", policy.ToServerPath(@"C:\Users\me\source\shop\api"));
        Assert.Equal("/sources/source", policy.ToServerPath(@"c:\users\ME\Source\"));
        Assert.Equal("/sources/source/shop", policy.ToServerPath("C:/Users/me/source/shop"));
        Assert.Equal("/sources/docs/guide", policy.ToServerPath("/home/me/docs/guide"));
        // Not inside a host folder, or with "..": unchanged, so the policy decides about the path as typed.
        Assert.Equal(@"C:\Users\me\sourcecode", policy.ToServerPath(@"C:\Users\me\sourcecode"));
        Assert.Equal(@"C:\Users\me\source\..\secrets", policy.ToServerPath(@"C:\Users\me\source\..\secrets"));
        Assert.Equal("/home/me/docs/../.ssh", policy.ToServerPath("/home/me/docs/../.ssh"));
        Assert.Equal("/home/me/Docs", policy.ToServerPath("/home/me/Docs")); // Linux paths are case-sensitive
        Assert.Equal(@"C:\Users\me\source\shop\api", policy.ToHostPath("/sources/source/shop/api"));
        Assert.Equal("/home/me/docs", policy.ToHostPath("/sources/docs"));
        Assert.Null(policy.ToHostPath("/sources/sourcecode"));
    }

    [Fact]
    public void A_windows_path_on_a_linux_server_that_no_host_folder_covers_says_how_to_share_it()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Windows paths are native on a Windows server.");
        var policy = new SourcePathPolicy(new SourcePathPolicyOptions { HostFolders = [new HostFolder(@"C:\Users\me\source", "/sources/source")] });
        var violation = policy.Check(@"C:\Users\me\Documents\handbook");
        Assert.Equal(SourcePathViolationReason.HostFolderNotShared, violation?.Reason);
        Assert.Contains("start file", violation!.Message, StringComparison.Ordinal);
        Assert.Equal(SourcePathViolationReason.HostFolderNotShared, policy.Check(@"C:\Users\me\source\..\Documents")?.Reason);
    }

    [Fact]
    public void Only_administrators_with_a_writing_session_may_browse()
    {
        var service = new SourcePolicyService(null!, null!, SourcePathPolicy.Unrestricted);
        Assert.Null(service.BrowseFolders(AccessScope.LocalAdministrator("test"), null).Problem);
        var reader = new AccessScope { IsAuthenticated = true, UserId = "r", DisplayName = "reader", ReadableProjects = new HashSet<string> { "shop" } };
        Assert.Throws<AccessDeniedException>(() => service.BrowseFolders(reader, null));
        var maintainer = reader with { ManageableProjects = new HashSet<string> { "shop" } };
        Assert.Throws<AccessDeniedException>(() => service.BrowseFolders(maintainer, null));
        var readOnlyKey = AccessScope.LocalAdministrator("api") with { ApiKeyId = "k", ApiKeyScopes = [ApiKeyScopes.Read, ApiKeyScopes.Admin] };
        Assert.Throws<AccessDeniedException>(() => service.BrowseFolders(readOnlyKey, null));
        Assert.Null(service.BrowseFolders(readOnlyKey with { ApiKeyScopes = [ApiKeyScopes.Read, ApiKeyScopes.Write, ApiKeyScopes.Admin] }, null).Problem);
    }

    [Fact]
    public async Task Projects_store_the_container_path_of_a_pasted_host_path()
    {
        var container = NewTempDirectory("mounted");
        var shop = Directory.CreateDirectory(Path.Combine(container, "shop")).FullName;
        await using var env = await TestEnvironment.CreateAsync(settingsOverrides: new Dictionary<string, string?>
        {
            ["ContextIndex:HostFolders:0:HostPath"] = @"E:\Projects", ["ContextIndex:HostFolders:0:ContainerPath"] = container,
        });
        var project = await env.CreateProjectAsync("hostpaths", ("shop", @"E:\Projects\shop", SourceKind.Documentation));
        Assert.Equal(shop, Path.GetFullPath(Assert.Single(project.Folders).Path));
    }
}
