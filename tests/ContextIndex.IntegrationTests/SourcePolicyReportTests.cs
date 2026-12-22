// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Settings;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Modules.Indexing;
using ContextIndex.Modules.Indexing.Coordination;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests;

/// <summary>
/// Migration guidance for the source policy: reasons and actionable messages, the violation report with configuration
/// snippets, the indexing diagnostics of rejected folders and the administrator API.
/// </summary>
public sealed class SourcePolicyReportTests
{
    private static string NewTempDirectory(string name)
    {
        var path = Path.Combine(Path.GetTempPath(), "ci-report-" + Guid.NewGuid().ToString("N")[..8], name);
        Directory.CreateDirectory(path);
        return path;
    }

    private static (Project, SourceFolder) Folder(string projectId, string name, string path, GitMode mode = GitMode.Auto, string? remote = null) =>
        (new Project { Id = projectId, Name = projectId.ToUpperInvariant() }, new SourceFolder { Id = Guid.NewGuid(), Name = name, Path = path, GitMode = mode, RemoteUrl = remote });

    [Fact]
    public void Central_mode_without_roots_reports_every_folder_with_a_snippet_for_all_of_them()
    {
        var docs = NewTempDirectory("docs");
        var repo = NewTempDirectory("repo");
        var policy = new SourcePathPolicy(new SourcePathPolicyOptions { DeploymentMode = DeploymentMode.Central });

        var violation = policy.Check(docs)!;
        Assert.Equal(SourcePathViolationReason.NoRootsConfigured, violation.Reason);
        Assert.Contains("ContextIndex:AllowedSourceRoots", violation.Message, StringComparison.Ordinal);
        Assert.Contains("ContextIndex__AllowedSourceRoots__0=" + docs, violation.Message, StringComparison.Ordinal);

        var report = SourcePolicyReport.Build(policy, [Folder("shop", "docs", docs), Folder("shop", "code", repo)]);
        Assert.True(report.RootsMissing);
        Assert.False(report.AnyLocalPath);
        Assert.Equal(2, report.Violations.Count);
        Assert.All(report.Violations, v => Assert.Equal(SourcePathViolationReason.NoRootsConfigured, v.Reason));
        Assert.Equal(new[] { docs, repo }.Order(StringComparer.OrdinalIgnoreCase), report.SuggestedRoots);
        var env = report.EnvironmentSnippet!.Split('\n');
        Assert.Equal(2, env.Length);
        Assert.All(env, line => Assert.StartsWith("ContextIndex__AllowedSourceRoots__", line, StringComparison.Ordinal));
        using var json = JsonDocument.Parse(report.AppSettingsSnippet!);
        var roots = json.RootElement.GetProperty("ContextIndex").GetProperty("AllowedSourceRoots").EnumerateArray().Select(e => e.GetString()!).ToList();
        Assert.Equal(report.SuggestedRoots, roots);

        // Applying the snippet accepts the folders.
        var fixedPolicy = new SourcePathPolicy(new SourcePathPolicyOptions { DeploymentMode = DeploymentMode.Central, AllowedSourceRoots = roots });
        Assert.Empty(SourcePolicyReport.Build(fixedPolicy, [Folder("shop", "docs", docs), Folder("shop", "code", repo)]).Violations);
    }

    [Fact]
    public void Outside_the_configured_roots_names_the_roots_and_keeps_them_in_the_snippet()
    {
        var root = NewTempDirectory("allowed");
        var inside = Directory.CreateDirectory(Path.Combine(root, "product")).FullName;
        var outside = NewTempDirectory("outside");
        var nested = Directory.CreateDirectory(Path.Combine(outside, "nested")).FullName;
        var policy = new SourcePathPolicy(new SourcePathPolicyOptions { AllowedSourceRoots = [root] });

        Assert.Null(policy.Check(inside));
        var violation = policy.Check(outside)!;
        Assert.Equal(SourcePathViolationReason.OutsideAllowedRoots, violation.Reason);
        Assert.StartsWith(SourcePathPolicy.NotAllowedMessage, violation.Message, StringComparison.Ordinal);
        Assert.Contains("Allowed roots: " + root + ".", violation.Message, StringComparison.Ordinal);
        Assert.Contains("ContextIndex__AllowedSourceRoots__1=" + outside, violation.Message, StringComparison.Ordinal);
        Assert.DoesNotContain(root, violation.Summary, StringComparison.Ordinal);

        var report = SourcePolicyReport.Build(policy, [Folder("a", "in", inside), Folder("a", "out", outside), Folder("b", "nested", nested)]);
        Assert.Equal(2, report.Violations.Count);
        // The nested folder is covered by its parent's suggestion; the configured root stays first in the complete list.
        Assert.Equal([outside], report.SuggestedRoots);
        Assert.Equal($"ContextIndex__AllowedSourceRoots__0={root}\nContextIndex__AllowedSourceRoots__1={outside}", report.EnvironmentSnippet);
    }

    [Fact]
    public void Data_directory_violations_explain_why_and_are_not_offered_as_configuration()
    {
        var data = NewTempDirectory("data");
        var keys = Directory.CreateDirectory(Path.Combine(data, "keys")).FullName;
        var policy = new SourcePathPolicy(new SourcePathPolicyOptions { DeniedPaths = [data] });

        foreach (var path in new[] { data, keys, Path.GetDirectoryName(data)! })
        {
            var violation = policy.Check(path)!;
            Assert.Equal(SourcePathViolationReason.DataDirectory, violation.Reason);
            Assert.Contains(data, violation.Message, StringComparison.Ordinal);
            Assert.Contains("never indexed", violation.Message, StringComparison.Ordinal);
            Assert.False(violation.FixableByConfiguration);
        }
        var report = SourcePolicyReport.Build(policy, [Folder("a", "keys", keys)]);
        Assert.Single(report.Violations);
        Assert.Empty(report.SuggestedRoots);
        Assert.Null(report.AppSettingsSnippet);
        Assert.Null(report.EnvironmentSnippet);
    }

    [Theory]
    [InlineData("relative/docs", SourcePathViolationReason.Relative)]
    [InlineData("", SourcePathViolationReason.Required)]
    [InlineData(@"\\?\C:\Windows", SourcePathViolationReason.DevicePath)]
    [InlineData(@"\\.\PhysicalDrive0", SourcePathViolationReason.DevicePath)]
    public void Paths_that_configuration_cannot_allow_have_their_own_reason(string path, SourcePathViolationReason reason)
    {
        var violation = new SourcePathPolicy(new SourcePathPolicyOptions()).Check(path)!;
        Assert.Equal(reason, violation.Reason);
        Assert.False(violation.FixableByConfiguration);
    }

    [Fact]
    public void Unc_paths_explain_how_to_allow_the_share()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "UNC paths exist only on Windows.");
        var share = @"\\fileserver.invalid\handbook";
        var policy = new SourcePathPolicy(new SourcePathPolicyOptions());
        var violation = policy.Check(share + @"\docs")!;
        Assert.Equal(SourcePathViolationReason.UncNotAllowed, violation.Reason);
        Assert.Contains(@"ContextIndex__AllowedSourceRoots__0=\\fileserver.invalid\handbook\docs", violation.Message, StringComparison.Ordinal);
        Assert.Null(new SourcePathPolicy(new SourcePathPolicyOptions { AllowedSourceRoots = [share] }).Check(share + @"\docs"));
    }

    [Fact]
    public void Link_escaping_a_root_reports_the_resolved_target()
    {
        var root = NewTempDirectory("allowed");
        var outside = NewTempDirectory("secret");
        var link = Path.Combine(root, "escape");
        CreateDirectoryLinkOrSkip(link, outside);
        var policy = new SourcePathPolicy(new SourcePathPolicyOptions { AllowedSourceRoots = [root] });

        var violation = policy.Check(link)!;
        Assert.Equal(SourcePathViolationReason.LinkOutsideAllowedRoots, violation.Reason);
        // The fully resolved location (temp folders may themselves sit behind links, e.g. macOS /var -> /private/var).
        Assert.Equal(SourcePathPolicy.Canonical(outside), violation.ResolvedPath, StringComparer.OrdinalIgnoreCase);
        Assert.Contains("resolves to " + violation.ResolvedPath, violation.Message, StringComparison.Ordinal);
        Assert.Equal(violation.ResolvedPath, violation.SuggestedEntry);
        // A link inside a root that points into the root is fine.
        var inner = Directory.CreateDirectory(Path.Combine(root, "inner")).FullName;
        var innerLink = Path.Combine(root, "inner-link");
        CreateDirectoryLinkOrSkip(innerLink, inner);
        Assert.Null(policy.Check(innerLink));
    }

    [Fact]
    public void Remote_hosts_outside_the_allow_list_get_a_host_snippet()
    {
        var policy = new SourcePathPolicy(new SourcePathPolicyOptions { AllowedRemoteHosts = ["git.example.org"] });
        var report = SourcePolicyReport.Build(policy, [Folder("a", "mirror", "", GitMode.RemoteMirror, "https://evil.example.com/team/repo.git")]);
        var violation = Assert.Single(report.Violations);
        Assert.Equal(SourcePathViolationReason.RemoteHostNotAllowed, violation.Reason);
        Assert.Contains("ContextIndex__Git__AllowedRemoteHosts__1=evil.example.com", violation.Message, StringComparison.Ordinal);
        Assert.Equal(["evil.example.com"], report.SuggestedRemoteHosts);
        Assert.Contains("ContextIndex__Git__AllowedRemoteHosts__0=git.example.org", report.EnvironmentSnippet, StringComparison.Ordinal);
        Assert.DoesNotContain("AllowedSourceRoots", report.EnvironmentSnippet, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Upgraded_central_server_reports_existing_folders_and_indexing_records_the_policy_diagnostic()
    {
        // Folders registered before the policy applied (written directly, as an upgrade leaves them).
        var policyOptions = new SourcePathPolicyOptions { DeploymentMode = DeploymentMode.Central };
        await using var env = await TestEnvironment.CreateAsync(configureServices: services =>
            services.AddSingleton(sp => new SourcePathPolicy(policyOptions with { DeniedPaths = [sp.GetRequiredService<DataPaths>().DataDirectory] })));
        var docs = env.CopyExamples("legacy-docs");
        await env.WithScopeAsync(async sp =>
        {
            var db = sp.GetRequiredService<IProjectsDb>();
            db.Projects.Add(new Project
            {
                Id = "legacy", Name = "Legacy", IndexingMode = IndexingMode.Manual,
                Folders =
                [
                    new SourceFolder { Name = "docs", Path = docs, Kind = SourceKind.Documentation, GitMode = GitMode.None },
                    new SourceFolder { Name = "keys", Path = Path.Combine(env.DataDirectory, "keys"), Kind = SourceKind.Documentation, GitMode = GitMode.None },
                ],
            });
            return await db.SaveChangesAsync();
        });

        var before = await env.WithScopeAsync(sp => sp.GetRequiredService<SourcePolicyService>().GetReportAsync(TestEnvironment.Admin));
        Assert.True(before.RootsMissing);
        Assert.Equal(["docs", "keys"], before.Violations.Select(v => v.FolderName));
        Assert.All(before.Violations, v => Assert.Null(v.LastReportedAt));
        Assert.Equal(SourcePathViolationReason.DataDirectory, before.Violations.Single(v => v.FolderName == "keys").Reason);
        Assert.Equal([docs], before.SuggestedRoots);

        var run = await env.IndexAsync("legacy");
        Assert.Equal(0, run.FilesDiscovered);
        var diagnostics = await env.WithScopeAsync(sp => sp.GetRequiredService<IIndexingDb>().IndexDiagnostics.AsNoTracking()
            .Where(d => d.RunId == run.Id && d.Component == SourcePolicyService.DiagnosticComponent).ToListAsync());
        Assert.Equal(2, diagnostics.Count);
        Assert.All(diagnostics, d => Assert.Equal(DiagnosticSeverity.Error, d.Severity));
        var docsDiagnostic = diagnostics.Single(d => d.Message.StartsWith("Folder 'docs'", StringComparison.Ordinal));
        Assert.Contains("ContextIndex:AllowedSourceRoots", docsDiagnostic.Message, StringComparison.Ordinal);
        // Diagnostics are visible to project readers: no server paths.
        Assert.All(diagnostics, d => Assert.DoesNotContain(env.Root, d.Message, StringComparison.OrdinalIgnoreCase));

        var after = await env.WithScopeAsync(sp => sp.GetRequiredService<SourcePolicyService>().GetReportAsync(TestEnvironment.Admin));
        Assert.All(after.Violations, v => Assert.NotNull(v.LastReportedAt));

        var reader = new AccessScope { IsAuthenticated = true, UserId = "r", DisplayName = "reader", ReadableProjects = new HashSet<string> { "legacy" } };
        await Assert.ThrowsAsync<AccessDeniedException>(() => env.WithScopeAsync(sp => sp.GetRequiredService<SourcePolicyService>().GetReportAsync(reader)));
        using var readerScope = env.Services.CreateScope();
        Assert.Throws<AccessDeniedException>(() => readerScope.ServiceProvider.GetRequiredService<SourcePolicyService>().CheckPath(reader, docs));
    }

    /// <summary>Creates a directory symbolic link, or a junction on Windows when symbolic links are not permitted.</summary>
    internal static void CreateDirectoryLinkOrSkip(string link, string target)
    {
        try
        {
            Directory.CreateSymbolicLink(link, target);
            return;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
        {
            if (!OperatingSystem.IsWindows()) Assert.Skip("Creating symbolic links is not permitted here: " + ex.Message);
        }
        // Junctions need no privilege on Windows.
        using var process = Process.Start(new ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", link, target])
        {
            RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
        })!;
        process.WaitForExit(10_000);
        Assert.SkipUnless(process.ExitCode == 0 && Directory.Exists(link),
            "Neither a symbolic link nor a junction could be created: " + process.StandardError.ReadToEnd());
    }
}

/// <summary>The administrator API for the source policy and the validation problem of a rejected folder.</summary>
public sealed class SourcePolicyApiTests(SourcePolicyApiTests.Fixture fixture) : IClassFixture<SourcePolicyApiTests.Fixture>
{
    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        public string AllowedRoot { get; } = TestPaths.NewTempDirectory("ci-allowed-");

        protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
        {
            ["ContextIndex:AllowedSourceRoots:0"] = AllowedRoot,
        };

        public async ValueTask InitializeAsync() => await EnsureAdminAsync();
    }

    [Fact]
    public async Task Administrators_get_policy_violations_and_snippets_others_are_denied()
    {
        var outside = TestPaths.NewTempDirectory("ci-outside-");
        var inside = Directory.CreateDirectory(Path.Combine(fixture.AllowedRoot, "docs")).FullName;
        using (var scope = fixture.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IProjectsDb>();
            db.Projects.Add(new Project
            {
                Id = "api-policy", Name = "API policy", IndexingMode = IndexingMode.Manual,
                Folders = [new SourceFolder { Name = "old", Path = outside, GitMode = GitMode.None }, new SourceFolder { Name = "ok", Path = inside, GitMode = GitMode.None }],
            });
            await db.SaveChangesAsync(TestContext.Current.CancellationToken);
        }

        var admin = await fixture.LoginAsync("admin", WebTestFactory.AdminPassword);
        var response = await admin.GetAsync("/api/v1/admin/source-policy", TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var root = json.RootElement;
        Assert.Equal("Local", root.GetProperty("deploymentMode").GetString());
        Assert.Equal([fixture.AllowedRoot], root.GetProperty("allowedSourceRoots").EnumerateArray().Select(e => e.GetString()));
        Assert.Equal(fixture.DataDirectory, root.GetProperty("deniedPaths")[0].GetString());
        var violation = Assert.Single(root.GetProperty("violations").EnumerateArray());
        Assert.Equal("api-policy", violation.GetProperty("projectId").GetString());
        Assert.Equal("old", violation.GetProperty("folderName").GetString());
        Assert.Equal(outside, violation.GetProperty("location").GetString());
        Assert.Equal("OutsideAllowedRoots", violation.GetProperty("reason").GetString());
        Assert.Contains("ContextIndex__AllowedSourceRoots__1=" + outside, violation.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Contains("ContextIndex__AllowedSourceRoots__0=" + fixture.AllowedRoot, root.GetProperty("environmentSnippet").GetString(), StringComparison.Ordinal);
        Assert.Contains("ContextIndex__AllowedSourceRoots__1=" + outside, root.GetProperty("environmentSnippet").GetString(), StringComparison.Ordinal);
        Assert.Contains("\"AllowedSourceRoots\"", root.GetProperty("appSettingsSnippet").GetString(), StringComparison.Ordinal);

        var check = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/source-policy/check?path=" + Uri.EscapeDataString(outside), TestContext.Current.CancellationToken);
        Assert.False(check.GetProperty("accepted").GetBoolean());
        Assert.Equal("OutsideAllowedRoots", check.GetProperty("reason").GetString());
        Assert.Equal("ContextIndex__AllowedSourceRoots__1=" + outside, check.GetProperty("suggestedEnvironmentVariable").GetString());
        var ok = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/source-policy/check?path=" + Uri.EscapeDataString(inside), TestContext.Current.CancellationToken);
        Assert.True(ok.GetProperty("accepted").GetBoolean());
        var missing = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/source-policy/check?path=" + Uri.EscapeDataString(Path.Combine(inside, "nope")), TestContext.Current.CancellationToken);
        Assert.Equal("DoesNotExist", missing.GetProperty("reason").GetString());

        // Saving a rejected folder returns the same message as a field error.
        var create = await admin.PostAsJsonAsync("/api/v1/manage/projects", new
        {
            id = "api-policy-new", name = "New", indexingMode = "Manual",
            folders = new[] { new { name = "docs", path = outside, kind = "Documentation", gitMode = "None" } },
        }, TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, create.StatusCode);
        using var problem = JsonDocument.Parse(await create.Content.ReadAsStringAsync(TestContext.Current.CancellationToken));
        var fieldError = problem.RootElement.GetProperty("errors").GetProperty("Folders[docs].Path")[0].GetString();
        Assert.Equal(check.GetProperty("message").GetString(), fieldError);

        var readerId = await fixture.CreateUserAsync("policy-reader", Roles.Reader);
        var reader = await fixture.LoginAsync("policy-reader", WebTestFactory.UserPassword);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync("/api/v1/admin/source-policy", TestContext.Current.CancellationToken)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync("/api/v1/admin/source-policy/check?path=C:%5C", TestContext.Current.CancellationToken)).StatusCode);
        var key = fixture.CreateKeyClient(await fixture.CreateKeyAsync(readerId));
        Assert.NotEqual(HttpStatusCode.OK, (await key.GetAsync("/api/v1/admin/source-policy", TestContext.Current.CancellationToken)).StatusCode);
    }

    [Fact]
    public async Task Administrators_browse_folder_names_within_the_policy_others_are_denied()
    {
        var docs = Directory.CreateDirectory(Path.Combine(fixture.AllowedRoot, "browse-docs")).FullName;
        await File.WriteAllTextAsync(Path.Combine(fixture.AllowedRoot, "browse-file.md"), "# never listed", TestContext.Current.CancellationToken);
        var admin = await fixture.LoginAsync("admin", WebTestFactory.AdminPassword);
        var start = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/source-policy/folders", TestContext.Current.CancellationToken);
        Assert.Equal([fixture.AllowedRoot], start.GetProperty("folders").EnumerateArray().Select(f => f.GetProperty("path").GetString()));
        var listing = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/source-policy/folders?path=" + Uri.EscapeDataString(fixture.AllowedRoot),
            TestContext.Current.CancellationToken);
        var names = listing.GetProperty("folders").EnumerateArray().Select(f => f.GetProperty("name").GetString()).ToList();
        Assert.Contains("browse-docs", names);
        Assert.DoesNotContain("browse-file.md", names);
        Assert.True(listing.GetProperty("selectable").GetBoolean());

        var climb = await admin.GetAsync("/api/v1/admin/source-policy/folders?path=" + Uri.EscapeDataString(Path.Combine(docs, "..", "..")), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.BadRequest, climb.StatusCode);
        var outside = await admin.GetAsync("/api/v1/admin/source-policy/folders?path=" + Uri.EscapeDataString(fixture.DataDirectory), TestContext.Current.CancellationToken);
        Assert.Equal(HttpStatusCode.NotFound, outside.StatusCode);

        var readerId = await fixture.CreateUserAsync("browse-reader", Roles.Reader);
        var reader = await fixture.LoginAsync("browse-reader", WebTestFactory.UserPassword);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.GetAsync("/api/v1/admin/source-policy/folders", TestContext.Current.CancellationToken)).StatusCode);
        var key = fixture.CreateKeyClient(await fixture.CreateKeyAsync(readerId));
        Assert.NotEqual(HttpStatusCode.OK, (await key.GetAsync("/api/v1/admin/source-policy/folders", TestContext.Current.CancellationToken)).StatusCode);
    }
}
