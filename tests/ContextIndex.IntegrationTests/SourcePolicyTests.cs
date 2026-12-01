// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests;

/// <summary>Which server paths and remotes may be registered as sources, and who may change them.</summary>
public sealed class SourcePolicyTests
{
    private static string NewTempDirectory(string name)
    {
        var path = Path.Combine(Path.GetTempPath(), "ci-policy-" + Guid.NewGuid().ToString("N")[..8], name);
        Directory.CreateDirectory(path);
        return path;
    }

    [Fact]
    public void Data_directory_its_ancestors_and_descendants_are_denied()
    {
        var data = NewTempDirectory("data");
        var sibling = Path.Combine(Path.GetDirectoryName(data)!, "sources");
        Directory.CreateDirectory(sibling);
        Directory.CreateDirectory(Path.Combine(data, "keys"));
        var policy = new SourcePathPolicy(new SourcePathPolicyOptions { DeniedPaths = [data] });
        Assert.NotNull(policy.Validate(data));
        Assert.NotNull(policy.Validate(Path.Combine(data, "keys")));
        Assert.NotNull(policy.Validate(Path.GetDirectoryName(data)!));
        Assert.NotNull(policy.Validate(data + Path.DirectorySeparatorChar + ".." + Path.DirectorySeparatorChar + "data"));
        Assert.Null(policy.Validate(sibling));
    }

    [Fact]
    public void Other_installation_locations_are_denied_and_the_program_directory_only_with_its_subfolders()
    {
        var backups = NewTempDirectory("backups");
        var certificates = NewTempDirectory("certs");
        var certificate = Path.Combine(certificates, "keyring.pfx");
        var program = NewTempDirectory("program");
        Directory.CreateDirectory(Path.Combine(program, "wwwroot"));
        var policy = new SourcePathPolicy(new SourcePathPolicyOptions { ProtectedPaths = [backups, certificate], ProtectedSubtrees = [program] });
        Assert.Equal(SourcePathViolationReason.InstallationDirectory, policy.Check(backups)?.Reason);
        Assert.Equal(SourcePathViolationReason.InstallationDirectory, policy.Check(Path.GetDirectoryName(backups))?.Reason);
        Assert.Equal(SourcePathViolationReason.InstallationDirectory, policy.Check(certificates)?.Reason);
        Assert.Equal(SourcePathViolationReason.InstallationDirectory, policy.Check(program)?.Reason);
        Assert.Equal(SourcePathViolationReason.InstallationDirectory, policy.Check(Path.Combine(program, "wwwroot"))?.Reason);
        // The parent of the program directory (a checkout the server runs from) stays indexable.
        Assert.Null(policy.Check(Path.GetDirectoryName(program)));
    }

    [Fact]
    public void Windows_paths_with_streams_wildcards_short_names_or_other_casing_cannot_reach_denied_paths()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows path syntax.");
        var data = NewTempDirectory("ContextIndexDataDirectory");
        var policy = new SourcePathPolicy(new SourcePathPolicyOptions { DeniedPaths = [data] });
        var sources = NewTempDirectory("sources");
        Assert.Null(policy.Check(sources));
        Assert.Equal(SourcePathViolationReason.InvalidCharacters, policy.Check(sources + "::$INDEX_ALLOCATION")?.Reason);
        Assert.Equal(SourcePathViolationReason.InvalidCharacters, policy.Check(sources + ":stream")?.Reason);
        Assert.Equal(SourcePathViolationReason.InvalidCharacters, policy.Check(Path.Combine(sources, "*"))?.Reason);
        Assert.Equal(SourcePathViolationReason.DataDirectory, policy.Check(data.ToUpperInvariant())?.Reason);
        var shortName = ShortName(data);
        Assert.SkipWhen(shortName is null || !shortName.Contains('~', StringComparison.Ordinal), "8.3 names are disabled on this volume.");
        Assert.Equal(SourcePathViolationReason.DataDirectory, policy.Check(shortName)?.Reason);
        Assert.Equal(SourcePathViolationReason.DataDirectory, policy.Check(Path.Combine(shortName!, "keys"))?.Reason);
    }

    /// <summary>The 8.3 form of an existing path (cmd's %~s), null when it cannot be determined.</summary>
    private static string? ShortName(string path)
    {
        using var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/d /c for %I in (\"{path}\") do @echo %~sI")
        {
            RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true,
        });
        if (process is null) return null;
        var output = process.StandardOutput.ReadToEnd().Trim();
        process.WaitForExit(10_000);
        return output.Length > 0 && Directory.Exists(output) ? output : null;
    }

    [Fact]
    public void Unc_device_and_relative_paths_are_rejected_and_environment_variables_are_not_expanded()
    {
        var policy = new SourcePathPolicy(new SourcePathPolicyOptions());
        Assert.NotNull(policy.Validate(@"\\?\C:\Windows"));
        Assert.NotNull(policy.Validate(@"\\.\PhysicalDrive0"));
        Assert.NotNull(policy.Validate("relative/folder"));
        Assert.NotNull(policy.Validate("%TEMP%"));
        Assert.Equal("%TEMP%", ProjectValidation.NormalizePath("%TEMP%").Split(Path.DirectorySeparatorChar).Last());
        if (OperatingSystem.IsWindows())
        {
            Assert.NotNull(policy.Validate(@"\\attacker.example\share\docs"));
            var allowed = new SourcePathPolicy(new SourcePathPolicyOptions { AllowedSourceRoots = [@"\\fileserver\docs"] });
            Assert.NotNull(allowed.Validate(@"\\attacker.example\share\docs"));
        }
    }

    [Fact]
    public void Central_mode_requires_allowed_roots()
    {
        var root = NewTempDirectory("allowed");
        var inside = Directory.CreateDirectory(Path.Combine(root, "product")).FullName;
        var outside = NewTempDirectory("outside");
        Assert.NotNull(new SourcePathPolicy(new SourcePathPolicyOptions { DeploymentMode = DeploymentMode.Central }).Validate(inside));
        var policy = new SourcePathPolicy(new SourcePathPolicyOptions { DeploymentMode = DeploymentMode.Central, AllowedSourceRoots = [root] });
        Assert.Null(policy.Validate(inside));
        Assert.Null(policy.Validate(root));
        Assert.NotNull(policy.Validate(outside));
        Assert.NotNull(policy.Validate(root + "-sibling"));
    }

    [Fact]
    public void Links_inside_an_allowed_root_that_point_outside_are_rejected()
    {
        var root = NewTempDirectory("allowed");
        var outside = NewTempDirectory("secret");
        var link = Path.Combine(root, "escape");
        try
        {
            Directory.CreateSymbolicLink(link, outside);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            Assert.Skip("Creating symbolic links is not permitted here: " + ex.Message);
        }
        var policy = new SourcePathPolicy(new SourcePathPolicyOptions { AllowedSourceRoots = [root] });
        Assert.NotNull(policy.Validate(link));
        var denied = new SourcePathPolicy(new SourcePathPolicyOptions { DeniedPaths = [outside] });
        Assert.NotNull(denied.Validate(link));
    }

    [Theory]
    [InlineData("https://git.example.org/team/repo.git", true)]
    [InlineData("ssh://git@git.example.org/team/repo.git", true)]
    [InlineData("git@git.example.org:team/repo.git", true)]
    [InlineData("file:///srv/repos/secret.git", false)]
    [InlineData("/srv/repos/secret.git", false)]
    [InlineData(@"C:\repos\secret", false)]
    [InlineData("https://user:token@git.example.org/team/repo.git", false)]
    [InlineData("https://token@git.example.org/team/repo.git", false)]
    [InlineData("ssh://user:secret@git.example.org/repo.git", false)]
    [InlineData("http://git.example.org/team/repo.git", false)]
    [InlineData("git://git.example.org/team/repo.git", false)]
    [InlineData("ext::sh -c touch% /tmp/pwned", false)]
    [InlineData("--upload-pack=touch /tmp/pwned", false)]
    public void Remote_urls_are_restricted_to_https_and_ssh_without_credentials(string url, bool expected) =>
        Assert.Equal(expected, ProjectValidation.IsSupportedRemote(url));

    [Fact]
    public void Remote_host_allow_list_is_enforced()
    {
        var policy = new SourcePathPolicy(new SourcePathPolicyOptions { AllowedRemoteHosts = ["git.example.org"] });
        Assert.Null(policy.ValidateRemote("https://git.example.org/team/repo.git"));
        Assert.Null(policy.ValidateRemote("git@GIT.example.org:team/repo.git"));
        Assert.NotNull(policy.ValidateRemote("https://evil.example.com/team/repo.git"));
    }

    [Fact]
    public async Task Folders_in_the_data_directory_cannot_be_registered_and_are_not_indexed()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var data = Path.Combine(env.Root, "data");
        await Assert.ThrowsAsync<ValidationException>(() => env.CreateProjectAsync("keys", ("keys", Path.Combine(data, "keys"), SourceKind.Documentation)));
        await Assert.ThrowsAsync<ValidationException>(() => env.CreateProjectAsync("root", ("all", env.Root, SourceKind.Documentation)));
    }

    [Fact]
    public async Task Maintainers_cannot_change_folder_locations_but_can_edit_names_schedule_and_exclusions()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var docs = env.CopyExamples("legacy-docs");
        var other = Directory.CreateDirectory(Path.Combine(env.Root, "sources", "other")).FullName;
        await env.CreateProjectAsync("legacy", ("docs", docs, SourceKind.Documentation));
        var maintainer = new AccessScope
        {
            IsAuthenticated = true, UserId = "m", DisplayName = "maintainer",
            ReadableProjects = new HashSet<string> { "legacy" }, ManageableProjects = new HashSet<string> { "legacy" },
        };
        async Task<Project> LoadAsync() => (await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().GetAsync(TestEnvironment.Admin, "legacy")))!;
        Task<Project> SaveAsync(Project p) => env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().UpdateAsync(maintainer, p));

        var changePath = await LoadAsync();
        changePath.Folders[0].Path = other;
        await Assert.ThrowsAsync<AccessDeniedException>(() => SaveAsync(changePath));

        var changeExtensions = await LoadAsync();
        changeExtensions.Folders[0].IncludeExtensions = [".config"];
        await Assert.ThrowsAsync<AccessDeniedException>(() => SaveAsync(changeExtensions));

        var addFolder = await LoadAsync();
        addFolder.Folders.Add(new SourceFolder { Name = "other", Path = other });
        await Assert.ThrowsAsync<AccessDeniedException>(() => SaveAsync(addFolder));

        var changeMode = await LoadAsync();
        changeMode.Folders[0].GitMode = GitMode.RemoteMirror;
        changeMode.Folders[0].RemoteUrl = "https://git.example.org/x.git";
        changeMode.Folders[0].GitRef = "main";
        await Assert.ThrowsAsync<AccessDeniedException>(() => SaveAsync(changeMode));

        var allowed = await LoadAsync();
        allowed.Name = "Legacy documentation";
        allowed.IndexingMode = IndexingMode.Interval;
        allowed.IntervalMinutes = 60;
        allowed.Folders[0].ExcludePatterns = ["drafts/"];
        var saved = await SaveAsync(allowed);
        Assert.Equal("Legacy documentation", saved.Name);

        var invalidPattern = await LoadAsync();
        invalidPattern.Folders[0].ExcludePatterns = ["[z-a]"];
        await Assert.ThrowsAsync<ValidationException>(() => SaveAsync(invalidPattern));
    }

    [Fact]
    public async Task Links_require_manage_permission_on_the_linked_project_with_a_uniform_message()
    {
        await using var env = await TestEnvironment.CreateAsync();
        await env.CreateProjectAsync("app", ("docs", env.CopyExamples("legacy-docs"), SourceKind.Documentation));
        await env.CreateProjectAsync("payroll");
        var maintainer = new AccessScope
        {
            IsAuthenticated = true, UserId = "m", DisplayName = "maintainer",
            ReadableProjects = new HashSet<string> { "app", "payroll" }, ManageableProjects = new HashSet<string> { "app" },
        };
        async Task<string> TryLinkAsync(string target)
        {
            var project = (await env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().GetAsync(TestEnvironment.Admin, "app")))!;
            project.Links.Add(new ProjectLink { ProjectId = "app", LinkedProjectId = target });
            var ex = await Assert.ThrowsAsync<ValidationException>(() => env.WithScopeAsync(sp => sp.GetRequiredService<ProjectService>().UpdateAsync(maintainer, project)));
            return ex.Errors["Links"][0].Replace(target, "<id>", StringComparison.Ordinal);
        }
        Assert.Equal(await TryLinkAsync("payroll"), await TryLinkAsync("does-not-exist"));
    }
}
