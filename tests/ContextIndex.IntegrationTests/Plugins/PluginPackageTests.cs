using ContextIndex.Core.Resources;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Indexing;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Plugins;
using ContextIndex.Modules.Identity;
using ContextIndex.Modules.Indexing.Analysis;
using ContextIndex.Modules.Projects;
using ContextIndex.Plugins.Licensing;
using ContextIndex.Plugins.Signing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Plugins;

/// <summary>Builds plugin packages (.cipkg) from Roslyn-compiled test plugins; keys are generated at runtime, nothing is stored.</summary>
internal static class TestPackages
{
    /// <summary>A content analyzer for <c>.lines</c> files: one entity per non-empty line, named "&lt;prefix&gt;&lt;line&gt;".</summary>
    public static string LinesPlugin(string id, string version, string prefix, string extra = "") => $$"""
        using System.Linq;
        using System.Threading;
        using System.Threading.Tasks;
        using ContextIndex.Core.Knowledge;
        using ContextIndex.Core.Plugins;

        namespace Acme;

        public sealed class LinesPlugin : IContextIndexPlugin
        {
            public string Id => "{{id}}";
            public string DisplayName => "Lines {{version}}";
            public string Version => "{{version}}";
            public void Register(IPluginRegistration registration)
            {
                {{extra}}
                registration.AddContentAnalyzer(new LinesAnalyzer());
            }
        }

        public sealed class LinesAnalyzer : IContentAnalyzer
        {
            public string Id => "lines";
            public string DisplayName => "Lines";
            public string Version => "{{version}}";
            public int Priority => 100;
            public bool CanAnalyze(SourceFileDescriptor file) => file.Extension == ".lines";
            public Task<DocumentAnalysis> AnalyzeAsync(AnalysisContext context, SourceFile file, CancellationToken cancellationToken)
            {
                var analysis = new DocumentAnalysis();
                var lines = file.Content.Split('\n');
                for (var i = 0; i < lines.Length; i++)
                {
                    var text = lines[i].Trim();
                    if (text.Length == 0) continue;
                    analysis.Entities.Add(new ExtractedEntity
                    {
                        Key = "line:" + EntityKey.Normalize(text), Kind = "class", Name = "{{prefix}}" + text, StartLine = i + 1, EndLine = i + 1,
                        Certainty = context.FactCertainty,
                    });
                }
                return Task.FromResult(analysis);
            }
        }
        """;

    public static string Manifest(string id, string version, string min = "0.9.0") => $$"""
        {
          "schemaVersion": 1, "id": "{{id}}", "name": "Lines", "version": "{{version}}", "publisher": { "name": "Acme Ltd" }, "license": "MIT",
          "pluginApiVersion": 1, "host": { "minVersion": "{{min}}" }, "capabilities": [ "content-analyzer" ], "activation": { "requiresRestart": false }
        }
        """;

    public static byte[] Compile(string assemblyName, string source, params string[] extraReferences)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(p => Path.GetFileName(p).StartsWith("System.", StringComparison.Ordinal) || Path.GetFileName(p) is "netstandard.dll" or "mscorlib.dll")
            .Append(typeof(IContextIndexPlugin).Assembly.Location)
            .Concat(extraReferences)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(p => MetadataReference.CreateFromFile(p));
        var compilation = CSharpCompilation.Create(assemblyName,
            [CSharpSyntaxTree.ParseText(source), CSharpSyntaxTree.ParseText("global using System; global using System.IO; global using System.Linq; global using System.Collections.Generic; global using System.Threading; global using System.Threading.Tasks;")],
            references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable, deterministic: true));
        using var output = new MemoryStream();
        var result = compilation.Emit(output);
        Assert.True(result.Success, string.Join("\n", result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        return output.ToArray();
    }

    /// <summary>Packs the given files (path → content) into a .cipkg, signed when a key is given.</summary>
    public static byte[] Pack(IReadOnlyDictionary<string, byte[]> files, PackageSigningKey? key = null)
    {
        var folder = Path.Combine(Path.GetTempPath(), "ci-pkg-" + Guid.NewGuid().ToString("N"));
        try
        {
            foreach (var (path, content) in files)
            {
                var target = Path.Combine(folder, path.Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.WriteAllBytes(target, content);
            }
            using var output = new MemoryStream();
            PluginPackageBuilder.Create(folder, output, key);
            return output.ToArray();
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    public static byte[] LinesPackage(string id, string version, string prefix, PackageSigningKey? key = null, string extra = "", string? manifest = null) => Pack(
        new Dictionary<string, byte[]>
        {
            ["Acme.Lines.dll"] = Compile("Acme.Lines", LinesPlugin(id, version, prefix, extra)),
            [PluginPackageArchive.ManifestFileName] = Encoding.UTF8.GetBytes(manifest ?? Manifest(id, version)),
            ["data/readme.txt"] = Encoding.UTF8.GetBytes("Lines plugin " + version),
        }, key);

    /// <summary>Rewrites one entry of a package (after signing) - what an attacker modifying a signed package would do.</summary>
    public static byte[] Modify(byte[] package, string path, byte[] content)
    {
        using var input = new ZipArchive(new MemoryStream(package), ZipArchiveMode.Read);
        using var output = new MemoryStream();
        using (var archive = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var entry in input.Entries)
            {
                var copy = archive.CreateEntry(entry.FullName);
                using var target = copy.Open();
                if (entry.FullName == path) target.Write(content);
                else entry.Open().CopyTo(target);
            }
        }
        return output.ToArray();
    }

    /// <summary>A package whose single extra entry has the given raw name (bypassing the builder's checks).</summary>
    public static byte[] WithRawEntry(byte[] package, string name, byte[] content)
    {
        var output = new MemoryStream();
        output.Write(package);
        output.Position = 0;
        using (var archive = new ZipArchive(output, ZipArchiveMode.Update, leaveOpen: true))
        {
            using var stream = archive.CreateEntry(name).Open();
            stream.Write(content);
        }
        return output.ToArray();
    }
}

/// <param name="extra">More settings (for example the licensing options).</param>
/// <param name="services">More test services (for example a fake license service behind the license service's HTTP client).</param>
public sealed class PackageWebFactory(IReadOnlyDictionary<string, string?>? extra = null, Action<IServiceCollection>? services = null) : WebTestFactory
{
    protected override IReadOnlyDictionary<string, string?> Settings { get; } = new Dictionary<string, string?>
    {
        ["ContextIndex:Plugins:Enabled"] = "true",
        ["ContextIndex:Plugins:PackageInstallAvailable"] = "true",
        ["ContextIndex:Plugins:MaxPackageSizeMegabytes"] = "2",
    }.Concat(extra ?? new Dictionary<string, string?>()).ToDictionary(p => p.Key, p => p.Value);

    protected override void ConfigureTestServices(IServiceCollection collection) => services?.Invoke(collection);

    public string Plugins => Path.Combine(DataDirectory, "plugins");

    public async Task CreateLinesProjectAsync(string id, string extension, string content)
    {
        var folder = Path.Combine(Root, "sources", id);
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "items" + extension), content);
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ProjectService>().CreateAsync(Admin, new Project
        {
            Id = id, Name = id, IndexingMode = IndexingMode.Manual,
            Folders = [new SourceFolder { Name = "src", Path = folder, Kind = SourceKind.Code, GitMode = GitMode.None, IncludeExtensions = [extension] }],
        });
    }

    public async Task<List<(string Action, bool Success, string? Details)>> AuditAsync(string prefix)
    {
        using var scope = Services.CreateScope();
        return (await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
                .Where(a => a.Action.StartsWith(prefix)).OrderBy(a => a.Id).Select(a => new { a.Action, a.Success, a.Details }).ToListAsync())
            .Select(a => (a.Action, a.Success, a.Details)).ToList();
    }
}

/// <summary>
/// Plug-and-play plugin packages through the administration API, all in one running host (no restart): upload, validation,
/// signatures and the trust store, approval, activation, hot update with atomic swap and unloading, removal, licenses and access control.
/// </summary>
public sealed class PluginPackageTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private PackageWebFactory factory = null!;
    private HttpClient admin = null!;

    public async ValueTask InitializeAsync()
    {
        factory = new PackageWebFactory();
        await factory.EnsureAdminAsync();
        admin = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
    }

    public async ValueTask DisposeAsync()
    {
        admin.Dispose();
        await factory.DisposeAsync();
    }

    private Task<HttpResponseMessage> UploadAsync(byte[] package, string name = "lines.cipkg", HttpClient? client = null)
    {
        var content = new ByteArrayContent(package);
        content.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.contextindex.plugin-package");
        return (client ?? admin).PostAsync($"/api/v1/admin/plugins/packages?fileName={Uri.EscapeDataString(name)}", content, Ct);
    }

    private async Task<JsonElement> InstallAsync(byte[] package)
    {
        var response = await UploadAsync(package);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private async Task<string> RejectedAsync(byte[] package, HttpStatusCode expected = HttpStatusCode.BadRequest)
    {
        var response = await UploadAsync(package);
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.StatusCode == expected, $"{response.StatusCode}: {body}");
        return body;
    }

    private async Task<JsonElement> OverviewAsync() => await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/plugins", Ct);

    private static JsonElement Plugin(JsonElement overview, string id) =>
        overview.GetProperty("plugins").EnumerateArray().Single(p => p.GetProperty("expectedPluginId").GetString() == id && p.GetProperty("fileOnDisk").GetBoolean());

    private async Task<JsonElement> ApproveAsync(JsonElement plugin)
    {
        var response = await admin.PostAsJsonAsync("/api/v1/admin/plugins/approvals", new
        {
            path = plugin.GetProperty("path").GetString(), sha256 = plugin.GetProperty("sha256").GetString(),
            manifestSha256 = plugin.GetProperty("manifestSha256").GetString(), confirmPluginId = plugin.GetProperty("expectedPluginId").GetString(),
        }, Ct);
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private Task SetPolicyAsync(bool allowUnverified) =>
        admin.PutAsJsonAsync("/api/v1/admin/plugins/package-policy", new { allowUnverified }, Ct).ContinueWith(t => Assert.Equal(HttpStatusCode.OK, t.Result.StatusCode), Ct);

    private async Task<IReadOnlyList<string>> EntitiesAsync(string project, string name)
    {
        var response = await admin.GetFromJsonAsync<JsonElement>($"/api/v1/entities?name={Uri.EscapeDataString(name)}&project={project}&pageSize=50", Ct);
        return response.GetProperty("items").EnumerateArray().Select(e => e.GetProperty("name").GetString()!).Order(StringComparer.Ordinal).ToList();
    }

    private PluginRuntime Runtime => factory.Services.GetRequiredService<PluginRuntime>();

    private IReadOnlyList<AnalyzerDescriptor> Analyzers() => factory.Services.GetRequiredService<AnalyzerRegistry>().Describe();

    private async Task<IReadOnlyList<PluginUnloadInfo>> WaitForUnloadAsync()
    {
        IReadOnlyList<PluginUnloadInfo> pending = [];
        for (var attempt = 0; attempt < 50; attempt++)
        {
            pending = Runtime.PendingUnloads(collect: true);
            if (pending.Count == 0) break;
            await Task.Delay(100, Ct);
        }
        return pending;
    }

    [Fact]
    public async Task A_package_is_installed_approved_updated_and_removed_without_a_restart()
    {
        const string id = "acme.hot-lines";
        await factory.CreateLinesProjectAsync("hot", ".lines", "alpha\nbeta\n");

        // Unsigned packages are refused by default (and the refusal is audited).
        var v1 = TestPackages.LinesPackage(id, "1.0.0", "v1:");
        Assert.Contains("not signed", await RejectedAsync(v1), StringComparison.Ordinal);
        Assert.Contains(await factory.AuditAsync("plugin.package.rejected"), a => !a.Success);
        await SetPolicyAsync(allowUnverified: true);

        var installed = await InstallAsync(v1);
        Assert.Equal("installed", installed.GetProperty("outcome").GetString());
        Assert.Equal("unsigned", installed.GetProperty("verification").GetProperty("state").GetString());
        Assert.Equal(id + "/Acme.Lines.dll", installed.GetProperty("path").GetString());
        Assert.True(File.Exists(Path.Combine(factory.Plugins, id, "data", "readme.txt")));
        Assert.False(Directory.EnumerateFileSystemEntries(Path.Combine(factory.Plugins, PluginPackageInstaller.StagingFolder)).Any());

        // Installed is not running: nothing loads before the approval.
        var plugin = Plugin(await OverviewAsync(), id);
        Assert.Equal("not-approved", plugin.GetProperty("status").GetString());
        Assert.Equal("unsigned", plugin.GetProperty("verification").GetProperty("state").GetString());
        Assert.True(plugin.GetProperty("canUninstall").GetBoolean());
        Assert.Contains(plugin.GetProperty("dependencies").EnumerateArray(), d => d.GetProperty("path").GetString() == id + "/data/readme.txt");
        Assert.DoesNotContain(Analyzers(), a => a.Id == "lines");

        var approved = await ApproveAsync(plugin);
        Assert.Equal("activated", approved.GetProperty("outcome").GetString());
        Assert.Equal("1.0.0", Assert.Single(Analyzers(), a => a.Id == "lines").Version);
        Assert.Equal(IndexRunStatus.Succeeded, (await factory.IndexAsync("hot")).Status);
        Assert.Equal(["v1:alpha"], await EntitiesAsync("hot", "alpha"));

        // Update: the new files are in place, but version 1 keeps running until version 2 is approved (no code runs unapproved).
        var updated = await InstallAsync(TestPackages.LinesPackage(id, "2.0.0", "v2:"));
        Assert.Equal("updated", updated.GetProperty("outcome").GetString());
        Assert.Equal("1.0.0", updated.GetProperty("previousVersion").GetString());
        var pending = Plugin(await OverviewAsync(), id);
        Assert.Equal("update-available", pending.GetProperty("status").GetString());
        Assert.Equal("1.0.0", pending.GetProperty("activeVersion").GetString());
        Assert.True(pending.GetProperty("canApprove").GetBoolean());
        Assert.Equal("1.0.0", Assert.Single(Analyzers(), a => a.Id == "lines").Version);
        Assert.DoesNotContain((await OverviewAsync()).GetProperty("plugins").EnumerateArray(), p => !p.GetProperty("fileOnDisk").GetBoolean());

        // Approving swaps the analyzers atomically and unloads version 1's load context.
        var swap = await ApproveAsync(pending);
        Assert.Equal("activated", swap.GetProperty("outcome").GetString());
        Assert.Contains("updated to version 2.0.0 without a restart", swap.GetProperty("message").GetString(), StringComparison.Ordinal);
        Assert.Equal("2.0.0", Assert.Single(Analyzers(), a => a.Id == "lines").Version);
        Assert.Empty(await WaitForUnloadAsync());
        var approvals = (await OverviewAsync()).GetProperty("approvals").EnumerateArray().Where(a => a.GetProperty("source").GetString() == "database").ToList();
        Assert.Equal(pending.GetProperty("sha256").GetString(), Assert.Single(approvals).GetProperty("sha256").GetString());
        Assert.Equal(IndexRunStatus.Succeeded, (await factory.IndexAsync("hot")).Status);
        Assert.Equal(["v2:alpha"], await EntitiesAsync("hot", "alpha"));

        // Uploading the same package again changes nothing.
        Assert.Equal("unchanged", (await InstallAsync(TestPackages.LinesPackage(id, "2.0.0", "v2:"))).GetProperty("outcome").GetString());

        // Remove: approvals revoked, deactivated immediately, folder gone, nothing restarted.
        var removed = await admin.DeleteAsync($"/api/v1/admin/plugins/packages/{id}", Ct);
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        Assert.Equal("uninstalled", (await removed.Content.ReadFromJsonAsync<JsonElement>(Ct)).GetProperty("outcome").GetString());
        Assert.DoesNotContain(Analyzers(), a => a.Id == "lines");
        Assert.False(Directory.Exists(Path.Combine(factory.Plugins, id)));
        Assert.Empty(await WaitForUnloadAsync());
        Assert.DoesNotContain((await OverviewAsync()).GetProperty("plugins").EnumerateArray(), p => p.GetProperty("expectedPluginId").GetString() == id);
        var actions = (await factory.AuditAsync("plugin.")).Select(a => a.Action).ToList();
        foreach (var action in new[] { "plugin.package.installed", "plugin.approved", "plugin.loaded", "plugin.package.updated", "plugin.unloaded", "plugin.package.uninstalled", "plugin.package-policy.changed" })
            Assert.Contains(action, actions);
    }

    [Fact]
    public async Task A_failed_update_leaves_the_running_version_active()
    {
        const string id = "acme.stable";
        await SetPolicyAsync(allowUnverified: true);
        await InstallAsync(TestPackages.LinesPackage(id, "1.0.0", "v1:"));
        await ApproveAsync(Plugin(await OverviewAsync(), id));
        // Version 2 registers a capability its manifest does not declare: activation fails after the approval.
        await InstallAsync(TestPackages.LinesPackage(id, "2.0.0", "v2:", extra: "registration.AddDiagramParser(null!);"));
        var result = await ApproveAsync(Plugin(await OverviewAsync(), id));
        Assert.Equal("failed", result.GetProperty("outcome").GetString());
        Assert.Equal("1.0.0", Assert.Single(Analyzers(), a => a.Id == "lines").Version);
        var approval = Assert.Single((await OverviewAsync()).GetProperty("approvals").EnumerateArray(), a => a.GetProperty("source").GetString() == "database");
        Assert.Equal("1.0.0", approval.GetProperty("version").GetString());
        Assert.Contains("plugin.update-rolled-back", (await factory.AuditAsync("plugin.")).Select(a => a.Action));
    }

    [Fact]
    public async Task A_plugin_that_keeps_its_load_context_alive_is_reported_as_unload_pending()
    {
        const string id = "acme.sticky";
        await SetPolicyAsync(allowUnverified: true);
        // A thread that never ends keeps the plugin's code referenced: its load context cannot be collected.
        var sticky = "var t = new System.Threading.Thread(() => System.Threading.Thread.Sleep(System.Threading.Timeout.Infinite)) { IsBackground = true }; t.Start();";
        await InstallAsync(TestPackages.LinesPackage(id, "1.0.0", "s:", extra: sticky));
        var plugin = Plugin(await OverviewAsync(), id);
        await ApproveAsync(plugin);
        var revoke = await admin.DeleteAsync($"/api/v1/admin/plugins/approvals/{plugin.GetProperty("sha256").GetString()}", Ct);
        Assert.Equal(HttpStatusCode.OK, revoke.StatusCode);
        Assert.DoesNotContain(Analyzers(), a => a.Id == "lines");
        // One pass of the runtime's collections (as the plugins page runs them), not WaitForUnloadAsync: waiting for an unload that cannot
        // happen ran 50 passes - 150 forced full garbage collections, each stopping every thread of the shared test process (the other
        // tests' servers froze for half a minute on CI and requests timed out).
        var pending = Assert.Single(Runtime.PendingUnloads(collect: true));
        Assert.Equal(id, pending.PluginId);
        Assert.Contains((await OverviewAsync()).GetProperty("pendingUnloads").EnumerateArray(), u => u.GetProperty("pluginId").GetString() == id);
    }

    [Fact]
    public async Task Publisher_signatures_are_verified_against_the_trust_store()
    {
        var acme = PublisherKeys.Generate();
        var key = new PackageSigningKey(acme.PrivateKeyPem, "Acme Ltd");
        var signed = TestPackages.LinesPackage("acme.signed", "1.0.0", "s:", key);

        // Not trusted yet: refused while unverified packages are not allowed.
        Assert.Contains("untrusted publisher key", await RejectedAsync(signed), StringComparison.Ordinal);

        // Trusting a key requires the out-of-band fingerprint.
        var preview = await (await admin.PostAsJsonAsync("/api/v1/admin/plugins/publishers/preview", new { publicKey = acme.PublicKey }, Ct)).Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(acme.Fingerprint, preview.GetProperty("fingerprint").GetString());
        var wrong = await admin.PostAsJsonAsync("/api/v1/admin/plugins/publishers", new { name = "Acme", publicKey = acme.PublicKey, expectedFingerprint = new string('0', 64) }, Ct);
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        Assert.Contains("expectedFingerprint", await wrong.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
        var added = await admin.PostAsJsonAsync("/api/v1/admin/plugins/publishers",
            new { name = "Acme", publicKey = acme.PublicKey, expectedFingerprint = PublisherKeys.FormatFingerprint(acme.Fingerprint).ToUpperInvariant() }, Ct);
        Assert.Equal(HttpStatusCode.OK, added.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PostAsJsonAsync("/api/v1/admin/plugins/publishers",
            new { name = "Acme", publicKey = acme.PublicKey, expectedFingerprint = acme.Fingerprint }, Ct)).StatusCode);

        var installed = await InstallAsync(signed);
        var verification = installed.GetProperty("verification");
        Assert.Equal("trusted", verification.GetProperty("state").GetString());
        Assert.Equal("Acme", verification.GetProperty("publisher").GetString());
        Assert.Equal(acme.Fingerprint, verification.GetProperty("fingerprint").GetString());
        var plugin = Plugin(await OverviewAsync(), "acme.signed");
        Assert.Equal("trusted", plugin.GetProperty("verification").GetProperty("state").GetString());

        using var reviewed = await admin.PostAsJsonAsync("/api/v1/admin/plugins/approvals", new
        {
            path = plugin.GetProperty("path").GetString(), sha256 = plugin.GetProperty("sha256").GetString(),
            manifestSha256 = plugin.GetProperty("manifestSha256").GetString(), reviewed = true,
        }, Ct);
        Assert.Equal(HttpStatusCode.OK, reviewed.StatusCode);
        var revoked = await admin.DeleteAsync("/api/v1/admin/plugins/approvals/" + plugin.GetProperty("sha256").GetString(), Ct);
        Assert.Equal(HttpStatusCode.OK, revoked.StatusCode);

        // Modified after signing: always refused, whatever the policy.
        await SetPolicyAsync(allowUnverified: true);
        var tampered = TestPackages.Modify(signed, "data/readme.txt", "patched"u8.ToArray());
        Assert.Contains("signature is invalid", await RejectedAsync(tampered), StringComparison.Ordinal);
        Assert.Contains("changed data/readme.txt", await RejectedAsync(tampered), StringComparison.Ordinal);
        // A signed package whose installed files are modified on disk can no longer be approved.
        File.WriteAllText(Path.Combine(factory.Plugins, "acme.signed", "data", "readme.txt"), "patched on disk");
        var modified = Plugin(await OverviewAsync(), "acme.signed");
        Assert.Equal("invalid", modified.GetProperty("verification").GetProperty("state").GetString());
        var approve = await admin.PostAsJsonAsync("/api/v1/admin/plugins/approvals", new
        {
            path = modified.GetProperty("path").GetString(), sha256 = modified.GetProperty("sha256").GetString(),
            manifestSha256 = modified.GetProperty("manifestSha256").GetString(), confirmPluginId = "acme.signed",
        }, Ct);
        Assert.Equal(HttpStatusCode.Conflict, approve.StatusCode);

        // Removing the key: the package's publisher is unverified from now on.
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync($"/api/v1/admin/plugins/publishers/{acme.Fingerprint}", Ct)).StatusCode);
        var other = TestPackages.LinesPackage("acme.other", "1.0.0", "o:", key);
        Assert.Equal("untrusted", (await InstallAsync(other)).GetProperty("verification").GetProperty("state").GetString());
        var actions = (await factory.AuditAsync("plugin.")).Select(a => a.Action).ToList();
        Assert.Contains("plugin.publisher-key.added", actions);
        Assert.Contains("plugin.publisher-key.removed", actions);
    }

    [Fact]
    public async Task Dangerous_oversized_and_incompatible_packages_are_rejected_before_anything_is_written()
    {
        await SetPolicyAsync(allowUnverified: true);
        var valid = TestPackages.LinesPackage("acme.valid", "1.0.0", "x:");
        Assert.Contains("relative path segment", await RejectedAsync(TestPackages.WithRawEntry(valid, "../evil.dll", [1, 2, 3])), StringComparison.Ordinal);
        Assert.Contains("absolute path", await RejectedAsync(TestPackages.WithRawEntry(valid, "/tmp/evil.dll", [1])), StringComparison.Ordinal);
        Assert.Contains("reserved device name", await RejectedAsync(TestPackages.WithRawEntry(valid, "aux.txt", [1])), StringComparison.Ordinal);
        Assert.Contains("not allowed in plugin packages", await RejectedAsync(TestPackages.WithRawEntry(valid, "run.exe", [1])), StringComparison.Ordinal);
        Assert.Contains("not a valid ZIP", await RejectedAsync("plain text"u8.ToArray()), StringComparison.Ordinal);
        Assert.Contains("requires ContextIndex 99.0.0", await RejectedAsync(TestPackages.LinesPackage("acme.future", "1.0.0", "x:",
            manifest: TestPackages.Manifest("acme.future", "1.0.0", min: "99.0.0"))), StringComparison.Ordinal);
        Assert.Contains("differs from the manifest id", await RejectedAsync(TestPackages.LinesPackage("acme.one", "1.0.0", "x:",
            manifest: TestPackages.Manifest("acme.two", "1.0.0"))), StringComparison.Ordinal);
        Assert.Contains("The manifest is invalid", await RejectedAsync(TestPackages.Modify(valid, PluginPackageArchive.ManifestFileName,
            Encoding.UTF8.GetBytes(TestPackages.Manifest("acme.valid", "not-a-version")))), StringComparison.Ordinal);
        var large = new byte[3 * 1024 * 1024];
        Random.Shared.NextBytes(large);
        await RejectedAsync(large, HttpStatusCode.RequestEntityTooLarge);
        // Nothing reached the plugins directory.
        Assert.DoesNotContain(Directory.EnumerateDirectories(factory.Plugins), d => !Path.GetFileName(d).StartsWith('.'));
        // The staging files are removed; a scanner that still holds a freshly extracted file delays that (retried in the background).
        var staging = Path.Combine(factory.Plugins, PluginPackageInstaller.StagingFolder);
        var deadline = DateTime.UtcNow + PluginPackageInstaller.BackgroundRetryWindow;
        while (Directory.EnumerateFileSystemEntries(staging).Any() && DateTime.UtcNow < deadline) await Task.Delay(200, Ct);
        var leftovers = Directory.EnumerateFileSystemEntries(staging).ToList();
        Assert.True(leftovers.Count == 0, "Staging leftovers: " + string.Join(", ", leftovers.Select(Path.GetFileName)));
        Assert.True((await factory.AuditAsync("plugin.package.rejected")).Count >= 8);
    }

    [Fact]
    public async Task Package_license_and_trust_administration_is_for_interactive_administrators_only()
    {
        var package = TestPackages.LinesPackage("acme.denied", "1.0.0", "d:");
        await factory.CreateUserAsync("maintainer", Roles.Maintainer);
        using var maintainer = await factory.LoginAsync("maintainer", WebTestFactory.UserPassword);
        var adminId = await factory.EnsureAdminAsync();
        using var apiKey = factory.CreateKeyClient(await factory.CreateKeyAsync(adminId));
        using var noCsrf = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
        noCsrf.DefaultRequestHeaders.Remove("X-Requested-With");
        foreach (var client in new[] { maintainer, apiKey })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await UploadAsync(package, client: client)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/v1/admin/plugins/publishers", Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsJsonAsync("/api/v1/admin/plugins/package-policy", new { allowUnverified = true }, Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PutAsync("/api/v1/admin/plugins/licenses/acme.denied", new StringContent("{}", Encoding.UTF8, "application/json"), Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync("/api/v1/admin/plugins/packages/acme.denied", Ct)).StatusCode);
        }
        Assert.Equal(HttpStatusCode.Forbidden, (await UploadAsync(package, client: noCsrf)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await noCsrf.PutAsJsonAsync("/api/v1/admin/plugins/package-policy", new { allowUnverified = true }, Ct)).StatusCode);
        Assert.Empty(Directory.Exists(factory.Plugins) ? Directory.EnumerateDirectories(factory.Plugins).Where(d => !Path.GetFileName(d).StartsWith('.')) : []);
        Assert.False((await (await admin.GetAsync("/api/v1/admin/plugins", Ct)).Content.ReadFromJsonAsync<JsonElement>(Ct))
            .GetProperty("packagePolicy").GetProperty("allowUnverified").GetBoolean());
    }

    /// <summary>The licensed sample, compiled with a publisher key generated for this test run.</summary>
    private static byte[] LicensedSamplePackage(PublisherKeyPair publisher, PackageSigningKey signing)
    {
        var root = PluginLoaderTests.FindRepositoryRoot()!;
        var sample = Path.Combine(root, "samples", "ContextIndex.Samples.LicensedAnalyzer");
        var source = File.ReadAllText(Path.Combine(sample, "LicensedGherkinPlugin.cs"))
            .Replace("internal const string PublisherPublicKey = \"\";", $"internal const string PublisherPublicKey = \"{publisher.PublicKey}\";", StringComparison.Ordinal);
        Assert.Contains(publisher.PublicKey, source, StringComparison.Ordinal);
        var licensing = typeof(LicenseGuard).Assembly.Location;
        return TestPackages.Pack(new Dictionary<string, byte[]>
        {
            ["ContextIndex.Samples.LicensedAnalyzer.dll"] = TestPackages.Compile("ContextIndex.Samples.LicensedAnalyzer", source, licensing),
            ["ContextIndex.Plugins.Licensing.dll"] = File.ReadAllBytes(licensing),
            [PluginPackageArchive.ManifestFileName] = File.ReadAllBytes(Path.Combine(sample, PluginPackageArchive.ManifestFileName)),
        }, signing);
    }

    /// <summary>
    /// A test NPU plugin (the npu-acceleration contract and a licence check, built here) as a signed package: without a licence the NPU is
    /// only offered and nothing is used; a licence activates it; a trial shows its days left; an ended trial falls back with "Trial ended" and keeps every setting.
    /// </summary>
    [Fact]
    public async Task The_NPU_acceleration_plugin_is_offered_without_a_licence_works_with_one_and_its_trial_ends_with_a_fallback()
    {
        const string id = "contextindex.npu-acceleration";
        var publisher = PublisherKeys.Generate();
        await admin.PostAsJsonAsync("/api/v1/admin/plugins/publishers", new { name = "Sample publisher", publicKey = publisher.PublicKey, expectedFingerprint = publisher.Fingerprint }, Ct);
        var licensing = typeof(LicenseGuard).Assembly.Location;
        var package = TestPackages.Pack(new Dictionary<string, byte[]>
        {
            ["Test.NpuAcceleration.dll"] = TestPackages.Compile("Test.NpuAcceleration", NpuTestPlugin.Replace("%KEY%", publisher.PublicKey, StringComparison.Ordinal), licensing),
            ["ContextIndex.Plugins.Licensing.dll"] = File.ReadAllBytes(licensing),
            [PluginPackageArchive.ManifestFileName] = System.Text.Encoding.UTF8.GetBytes(NpuTestManifest),
        }, new PackageSigningKey(publisher.PrivateKeyPem, "Sample publisher"));
        await InstallAsync(package);
        await ApproveAsync(Plugin(await OverviewAsync(), id));
        var selection = await admin.PutAsJsonAsync("/api/v1/admin/extension-points/npu-acceleration/selection", new { keys = new[] { id + "/npu" } }, Ct);
        Assert.True(selection.IsSuccessStatusCode, await selection.Content.ReadAsStringAsync(Ct));
        var supported = ContextIndex.Infrastructure.Npu.NpuExecutionProviders.SystemUnsupported() is null;
        async Task<JsonElement> NpuAsync() => (await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/npu?refresh=true", Ct)).GetProperty("environment");

        // No licence: offered with the plugin, nothing used.
        var none = await NpuAsync();
        if (supported) Assert.Contains(none.GetProperty("unavailable").GetString(), new[] { NpuSupportReasons.PluginRequired, NpuSupportReasons.PluginUnlicensed });
        Assert.False(none.GetProperty("pluginActive").GetBoolean());
        Assert.Empty(none.GetProperty("devices").EnumerateArray());
        Assert.Equal(id, none.GetProperty("pluginId").GetString());
        if (!supported) return;

        var instance = (await OverviewAsync()).GetProperty("instanceId").GetString()!;
        async Task LicenseAsync(LicensePayload payload)
        {
            var response = await admin.PutAsync($"/api/v1/admin/plugins/licenses/{id}?fileName=npu.cilic", new ByteArrayContent(LicenseIssuer.Issue(payload, publisher.PrivateKeyPem)), Ct);
            Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync(Ct));
        }
        LicensePayload Paid() => new()
        {
            LicenseId = "LIC-NPU-1", PluginId = id, Licensee = "Example GmbH", InstanceId = instance, IssuedAt = DateTimeOffset.UtcNow.AddDays(-1),
            ExpiresAt = DateTimeOffset.UtcNow.AddDays(30), Features = ["npu-acceleration"],
        };

        // A licence: the pack is used (its provider and NPU are listed).
        await LicenseAsync(Paid());
        var licensed = await NpuAsync();
        Assert.True(licensed.GetProperty("pluginActive").GetBoolean(), licensed.ToString());
        Assert.False(licensed.TryGetProperty("unavailable", out var reason) && reason.ValueKind != JsonValueKind.Null, licensed.ToString());
        Assert.Single(licensed.GetProperty("devices").EnumerateArray());
        Assert.False(licensed.TryGetProperty("trialDaysLeft", out var days) && days.ValueKind != JsonValueKind.Null);

        // A trial: works, with the days left.
        await LicenseAsync(LicenseTrials.Payload(id, "trial@example.org", instance, DateTimeOffset.UtcNow.AddHours(-1), features: ["npu-acceleration"]));
        var trial = await NpuAsync();
        Assert.True(trial.GetProperty("pluginActive").GetBoolean(), trial.ToString());
        Assert.Equal(3, trial.GetProperty("trialDaysLeft").GetInt32());

        // The trial ended: the NPU is no longer used, the reason says so, and the selection is kept.
        await LicenseAsync(LicenseTrials.Payload(id, "trial@example.org", instance, DateTimeOffset.UtcNow.AddDays(-4), features: ["npu-acceleration"]));
        var ended = await NpuAsync();
        Assert.Equal(NpuSupportReasons.TrialEnded, ended.GetProperty("unavailable").GetString());
        Assert.False(ended.GetProperty("pluginActive").GetBoolean());
        Assert.Empty(ended.GetProperty("devices").EnumerateArray());
        var points = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/extension-points", Ct);
        Assert.Contains(id + "/npu", points.ToString(), StringComparison.Ordinal);
    }

    private const string NpuTestManifest = """
        {
          "schemaVersion": 1, "id": "contextindex.npu-acceleration", "name": "NPU acceleration (test)", "version": "1.0.0",
          "description": "Test NPU plugin.", "publisher": { "name": "Sample publisher" },
          "license": "LicenseRef-ContextIndex-SAL-1.0", "pluginApiVersion": 1, "pluginApiMinorVersion": 3, "host": { "minVersion": "0.9.0" },
          "capabilities": [ "npu-acceleration" ], "activation": { "requiresRestart": false }
        }
        """;

    /// <summary>The test plugin: the npu-acceleration contract with a built-in (CoreML-like) provider, behind a licence check.</summary>
    private const string NpuTestPlugin = """
        using ContextIndex.Core.Plugins;
        using ContextIndex.Plugins.Licensing;

        namespace Test.NpuAcceleration;

        public sealed class TestNpuPlugin : IContextIndexPlugin
        {
            public string Id => "contextindex.npu-acceleration";
            public string DisplayName => "NPU acceleration (test)";
            public string Version => "1.0.0";

            public void Register(IPluginRegistration registration)
            {
                var guard = new LicenseGuard(registration.Host, new LicenseGuardOptions
                {
                    PluginId = Id, PublisherPublicKeys = ["%KEY%"], ClockSecret = System.Text.Encoding.UTF8.GetBytes("test-npu-clock-secret-0123456789"),
                });
                registration.AddExtension(new TestNpuPack(guard));
            }
        }

        public sealed class TestNpuPack(LicenseGuard guard) : INpuAccelerationPack
        {
            public string Id => "npu";
            public string DisplayName => "Test NPU pack";

            public async System.Threading.Tasks.Task<NpuPackDetection> DetectAsync(NpuPackRequest request, System.Threading.CancellationToken cancellationToken)
            {
                await guard.EnsureLicensedAsync("npu-acceleration", cancellationToken);
                return new NpuPackDetection([new NpuPackProvider("CoreMLExecutionProvider", "Test", "Test (built-in)", "built-in", NpuPackProviderStates.Ready, "1", true, null, false, null)], null, null);
            }

            public System.Threading.Tasks.Task<NpuPackDetection> InstallAsync(NpuPackRequest request, string provider, System.Threading.CancellationToken cancellationToken) =>
                DetectAsync(request, cancellationToken);

            public async System.Threading.Tasks.Task<NpuSessionDescription> DescribeSessionAsync(NpuSessionRequest request, System.Threading.CancellationToken cancellationToken)
            {
                await guard.EnsureLicensedAsync("npu-acceleration", cancellationToken);
                return new NpuSessionDescription(new System.Collections.Generic.Dictionary<string, string>(), new System.Collections.Generic.Dictionary<string, string>(), null, AppendByName: true);
            }
        }
        """;

    [Fact]
    public async Task A_licensed_plugin_refuses_work_without_a_valid_license_and_keeps_existing_data()
    {
        const string id = "sample-licensed-gherkin";
        var publisher = PublisherKeys.Generate();
        await admin.PostAsJsonAsync("/api/v1/admin/plugins/publishers", new { name = "Sample publisher", publicKey = publisher.PublicKey, expectedFingerprint = publisher.Fingerprint }, Ct);
        await InstallAsync(LicensedSamplePackage(publisher, new PackageSigningKey(publisher.PrivateKeyPem, "Sample publisher")));
        await ApproveAsync(Plugin(await OverviewAsync(), id));
        await factory.CreateLinesProjectAsync("specs", ".feature", "Feature: Checkout\n\n  Scenario: Pay by card\n  Scenario: Pay by invoice\n");
        var overview = await OverviewAsync();
        var instance = overview.GetProperty("instanceId").GetString()!;
        Assert.True(Guid.TryParse(instance, out _));

        // No license: the analyzer refuses (a warning, not a failure) and the administration page shows why.
        var unlicensed = await factory.IndexAsync("specs");
        Assert.Equal(IndexRunStatus.Succeeded, unlicensed.Status);
        Assert.Empty(await EntitiesAsync("specs", "Pay by card"));
        var license = Plugin(await OverviewAsync(), id).GetProperty("license");
        Assert.True(license.GetProperty("licensed").GetBoolean());
        Assert.Equal(PluginLicenseStates.Missing, license.GetProperty("status").GetProperty("state").GetString());

        // A license for another plugin is refused by the host.
        LicensePayload Payload(string? bound, string plugin = id, DateTimeOffset? expires = null) => new()
        {
            LicenseId = "LIC-" + Guid.NewGuid().ToString("N")[..6], PluginId = plugin, Licensee = "Example GmbH", InstanceId = bound,
            IssuedAt = DateTimeOffset.UtcNow.AddDays(-1), ExpiresAt = expires ?? DateTimeOffset.UtcNow.AddDays(30), GraceDays = 3, Features = ["scenarios"],
        };
        Task<HttpResponseMessage> PutLicense(byte[] file) => admin.PutAsync($"/api/v1/admin/plugins/licenses/{id}?fileName=example.cilic", new ByteArrayContent(file), Ct);
        var foreign = await PutLicense(LicenseIssuer.Issue(Payload(instance, plugin: "acme.other"), publisher.PrivateKeyPem));
        Assert.Equal(HttpStatusCode.BadRequest, foreign.StatusCode);

        // Bound to another installation: installed, but the plugin reports it and still refuses.
        var elsewhere = await (await PutLicense(LicenseIssuer.Issue(Payload(Guid.NewGuid().ToString()), publisher.PrivateKeyPem))).Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(PluginLicenseStates.WrongInstance, elsewhere.GetProperty("status").GetProperty("state").GetString());

        // Signed by a key the plugin does not embed.
        var stranger = PublisherKeys.Generate();
        var forged = await (await PutLicense(LicenseIssuer.Issue(Payload(instance), stranger.PrivateKeyPem))).Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(PluginLicenseStates.Invalid, forged.GetProperty("status").GetProperty("state").GetString());
        Assert.Equal("unknown", forged.GetProperty("hostSignature").GetString());

        // A valid license for this installation: the plugin re-checks immediately and works.
        var valid = await PutLicense(LicenseIssuer.Issue(Payload(instance), publisher.PrivateKeyPem));
        Assert.Equal(HttpStatusCode.OK, valid.StatusCode);
        var info = await valid.Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(PluginLicenseStates.Valid, info.GetProperty("status").GetProperty("state").GetString());
        Assert.Equal("Example GmbH", info.GetProperty("licensee").GetString());
        Assert.Equal(instance, info.GetProperty("boundInstanceId").GetString());
        Assert.Equal("trusted", info.GetProperty("hostSignature").GetString());
        Assert.Equal(IndexRunStatus.Succeeded, (await factory.IndexAsync("specs")).Status);
        Assert.Equal(["Pay by card"], await EntitiesAsync("specs", "Pay by card"));

        // The clock high-water mark is kept in both locations: the management database and the plugin data directory.
        using (var scope = factory.Services.CreateScope())
            Assert.True(await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().PluginProtectedValues
                .AnyAsync(v => v.PluginId == id && v.Key == TamperEvidentClock.StoreKey, Ct));
        Assert.True(File.Exists(Path.Combine(factory.DataDirectory, "plugin-data", id, "protected", TamperEvidentClock.StoreKey + ".bin")));

        // Removing the license: the plugin degrades but existing results stay in the index (unchanged files are not re-analyzed).
        var removed = await (await admin.DeleteAsync($"/api/v1/admin/plugins/licenses/{id}", Ct)).Content.ReadFromJsonAsync<JsonElement>(Ct);
        Assert.Equal(PluginLicenseStates.Missing, removed.GetProperty("status").GetProperty("state").GetString());
        Assert.Equal(IndexRunStatus.Succeeded, (await factory.IndexAsync("specs")).Status);
        Assert.Equal(["Pay by card"], await EntitiesAsync("specs", "Pay by card"));
        var entries = await factory.AuditAsync("plugin.license.");
        Assert.Equal(3, entries.Count(a => a.Action == "plugin.license.uploaded" && a.Success));
        // The refused upload (the license of another plugin) is recorded as a failure with its reason.
        Assert.Contains(entries, a => a.Action == "plugin.license.uploaded" && !a.Success && !string.IsNullOrEmpty(a.Details));
        Assert.Contains(entries, a => a.Action == "plugin.license.removed");
    }
}
