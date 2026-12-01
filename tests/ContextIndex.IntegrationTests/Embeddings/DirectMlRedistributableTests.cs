// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Security;
using ContextIndex.Infrastructure.Embeddings;
using ContextIndex.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace ContextIndex.IntegrationTests.Embeddings;

/// <summary>A NuGet v3 feed in memory: service index, registration leaf, catalog entry (SHA-512) and the package of Microsoft.AI.DirectML 1.15.4.</summary>
public sealed class FakeNuGetFeed : HttpMessageHandler
{
    public const string Index = "https://feed.test/v3/index.json";
    public const string License = "MICROSOFT SOFTWARE LICENSE TERMS\nMICROSOFT DIRECTX MACHINE LEARNING (DIRECTML)\n(test copy)\n";

    public FakeNuGetFeed()
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string name, string content)
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
                writer.Write(content);
            }
            Add("Microsoft.AI.DirectML.nuspec", """
                <?xml version="1.0" encoding="utf-8"?>
                <package xmlns="http://schemas.microsoft.com/packaging/2013/05/nuspec.xsd"><metadata><id>Microsoft.AI.DirectML</id><version>1.15.4</version>
                <license type="file">LICENSE.txt</license></metadata></package>
                """);
            Add("LICENSE.txt", License);
            foreach (var architecture in new[] { "x64-win", "arm64-win", "x86-win" }) Add($"bin/{architecture}/DirectML.dll", "not a real DLL: " + architecture);
            Add("bin/x64-win/DirectML.pdb", "symbols are not extracted");
            Add("../../outside.txt", "never extracted");
        }
        Package = stream.ToArray();
    }

    /// <summary>A feed that serves <paramref name="package"/> (the real redistributable from the NuGet cache in the opt-in hardware test).</summary>
    public FakeNuGetFeed(byte[] package) => Package = package;

    public byte[] Package { get; }
    public string Sha512 => Convert.ToBase64String(SHA512.HashData(Package));
    /// <summary>Serve a package that differs from the catalog's hash.</summary>
    public bool Tampered { get; set; }
    public int PackageDownloads { get; private set; }
    public List<string> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var url = request.RequestUri!.ToString();
        lock (Requests) Requests.Add(url);
        HttpResponseMessage Json(object value) => new(HttpStatusCode.OK) { Content = JsonContent.Create(value) };
        return Task.FromResult(url switch
        {
            Index => Json(new
            {
                version = "3.0.0",
                resources = new object[]
                {
                    new Dictionary<string, string> { ["@id"] = "https://feed.test/v3/flat/", ["@type"] = "PackageBaseAddress/3.0.0" },
                    new Dictionary<string, string> { ["@id"] = "https://feed.test/v3/registration/", ["@type"] = "RegistrationsBaseUrl" },
                },
            }),
            "https://feed.test/v3/registration/microsoft.ai.directml/1.15.4.json" => Json(new { catalogEntry = "https://feed.test/v3/catalog/microsoft.ai.directml.1.15.4.json" }),
            "https://feed.test/v3/catalog/microsoft.ai.directml.1.15.4.json" => Json(new { packageHash = Sha512, packageHashAlgorithm = "SHA512", packageSize = Package.Length }),
            "https://feed.test/v3/flat/microsoft.ai.directml/1.15.4/microsoft.ai.directml.1.15.4.nupkg" => PackageResponse(),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        });
    }

    private HttpResponseMessage PackageResponse()
    {
        PackageDownloads++;
        var bytes = Package.ToArray();
        if (Tampered) bytes[^1] ^= 0xFF;
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
    }
}

/// <summary>Windows 10: DirectML exists in the build, but Windows' own DirectML (1.13.1 here) is too old.</summary>
public sealed class OutdatedDirectMlDetector : IEmbeddingGpuDetector
{
    public string? GpuUnsupported() => EmbeddingHardwareReasons.DirectMlOutdated;

    public IReadOnlyList<DxgiAdapter> Adapters() => FakeEmbeddingGpuDetector.Laptop;

    public DirectMlLibrary? DirectMl() => new()
    {
        Source = DirectMlSource.System, Path = @"C:\Windows\System32\DirectML.dll", Version = "1.13.1", FileVersion = "1.13.1", Sufficient = false,
    };
}

/// <summary>
/// The DirectML redistributable for Windows 10 against a fake NuGet feed (<c>/api/v1/admin/embedding-hardware/directml</c>): offered only where
/// Windows' DirectML is too old; the download is checked against the catalog's SHA-512 and deleted when it does not match; the licence comes
/// from the package and must be accepted by its hash; only DirectML.dll of this architecture and the licence reach the data directory; every
/// step is audited; administrators only.
/// </summary>
public sealed class DirectMlRedistributableTests(DirectMlRedistributableTests.Fixture fixture) : IClassFixture<DirectMlRedistributableTests.Fixture>
{
    public sealed class Fixture : WebTestFactory, IAsyncLifetime
    {
        public FakeNuGetFeed Feed { get; } = new();

        protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?>
        {
            ["ContextIndex:Embeddings:DirectMlFeed"] = FakeNuGetFeed.Index,
        };

        protected override void ConfigureTestServices(IServiceCollection services)
        {
            base.ConfigureTestServices(services);
            services.RemoveAll<IEmbeddingGpuDetector>();
            services.AddSingleton<IEmbeddingGpuDetector, OutdatedDirectMlDetector>();
            services.AddHttpClient(DirectMlRedistributableService.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => Feed);
        }

        public async ValueTask InitializeAsync()
        {
            await EnsureAdminAsync();
            await CreateUserAsync("dml-reader", Roles.Reader);
        }

        public Task<HttpClient> AdminAsync() => LoginAsync("admin", AdminPassword);
    }

    private const string Url = "/api/v1/admin/embedding-hardware";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly SemaphoreSlim Sequential = new(1, 1);

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadAsStringAsync(Ct);
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode}: {body}");
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    private async Task<List<ContextIndex.Core.Auditing.AuditEvent>> AuditAsync(string action)
    {
        using var scope = fixture.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
            .Where(a => a.Action == action).OrderBy(a => a.Id).ToListAsync(Ct);
    }

    private async Task ResetAsync(HttpClient admin)
    {
        fixture.Feed.Tampered = false;
        await admin.DeleteAsync(Url + "/directml", Ct);
        Assert.False(Directory.Exists(DirectMlRedistributable.DownloadDirectory(fixture.DataDirectory)));
    }

    [Fact]
    public async Task Windows_10_gets_the_redistributable_offered_and_it_installs_only_after_its_license_is_accepted()
    {
        await Sequential.WaitAsync(Ct);
        try
        {
            var admin = await fixture.AdminAsync();
            await ResetAsync(admin);
            var overview = await JsonAsync(await admin.GetAsync(Url, Ct));
            Assert.Equal(EmbeddingHardwareReasons.DirectMlOutdated, overview.GetProperty("gpuUnavailableReason").GetString());
            // The GPUs are listed, but cannot be chosen.
            Assert.Equal(2, overview.GetProperty("gpus").GetArrayLength());
            Assert.All(overview.GetProperty("defaultOptions").EnumerateArray().Skip(2), o => Assert.False(o.GetProperty("enabled").GetBoolean()));
            var status = overview.GetProperty("directMl");
            Assert.True(status.GetProperty("needed").GetBoolean());
            Assert.True(status.GetProperty("canInstall").GetBoolean());
            Assert.Equal("1.13.1", status.GetProperty("library").GetProperty("version").GetString());
            Assert.Equal("1.14.0", status.GetProperty("minimum").GetString());
            Assert.False(status.TryGetProperty("installed", out var none) && none.ValueKind != JsonValueKind.Null);

            // Installing before downloading, or without the licence, is refused.
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(Url + "/directml/install", new { licenseAccepted = true, licenseSha256 = "00" }, Ct)).StatusCode);

            var download = await JsonAsync(await admin.PostAsync(Url + "/directml/download", null, Ct));
            Assert.Equal(FakeNuGetFeed.License, download.GetProperty("licenseText").GetString());
            var licenseSha = download.GetProperty("licenseSha256").GetString()!;
            Assert.Equal(DirectMlDownloader.Sha256(FakeNuGetFeed.License), licenseSha);
            Assert.Equal(fixture.Feed.Sha512, download.GetProperty("packageSha512").GetString());
            Assert.False(Directory.Exists(DirectMlRedistributable.VersionDirectory(fixture.DataDirectory)));
            Assert.True((await JsonAsync(await admin.GetAsync(Url, Ct))).GetProperty("directMl").GetProperty("downloaded").GetBoolean());
            // Asking again shows the waiting download without downloading it again.
            var downloads = fixture.Feed.PackageDownloads;
            Assert.Equal(licenseSha, (await JsonAsync(await admin.PostAsync(Url + "/directml/download", null, Ct))).GetProperty("licenseSha256").GetString());
            Assert.Equal(downloads, fixture.Feed.PackageDownloads);

            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(Url + "/directml/install", new { licenseAccepted = false, licenseSha256 = licenseSha }, Ct)).StatusCode);
            Assert.Equal(HttpStatusCode.BadRequest, (await admin.PostAsJsonAsync(Url + "/directml/install", new { licenseAccepted = true, licenseSha256 = new string('0', 64) }, Ct)).StatusCode);
            Assert.False(Directory.Exists(DirectMlRedistributable.VersionDirectory(fixture.DataDirectory)));

            var installed = await JsonAsync(await admin.PostAsJsonAsync(Url + "/directml/install", new { licenseAccepted = true, licenseSha256 = licenseSha }, Ct));
            Assert.True(installed.GetProperty("changed").GetBoolean());
            // The stand-in DLL cannot be loaded: in a DirectML build on Windows the change waits for a restart, elsewhere nothing would load it.
            Assert.Equal(OperatingSystem.IsWindows() && EmbeddingGpuSupport.DirectMlProvider, installed.GetProperty("restartRequired").GetBoolean());

            // Only the DLL of this architecture and the licence are in the data directory, with the install manifest; nothing else of the package.
            var directory = DirectMlRedistributable.VersionDirectory(fixture.DataDirectory);
            Assert.Equal(["DirectML.dll", "LICENSE.txt", "install.json"], Directory.GetFiles(directory).Select(Path.GetFileName).Order(StringComparer.Ordinal));
            var architecture = DirectMlRuntime.PackageFolder(System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture)!;
            Assert.Equal("not a real DLL: " + architecture, await File.ReadAllTextAsync(Path.Combine(directory, "DirectML.dll"), Ct));
            Assert.Equal(FakeNuGetFeed.License, await File.ReadAllTextAsync(Path.Combine(directory, "LICENSE.txt"), Ct));
            Assert.False(File.Exists(Path.Combine(fixture.DataDirectory, "native", "outside.txt")));
            Assert.False(File.Exists(Path.Combine(fixture.DataDirectory, "outside.txt")));
            Assert.False(Directory.Exists(DirectMlRedistributable.DownloadDirectory(fixture.DataDirectory)));
            var manifest = DirectMlRedistributable.ReadInstallation(fixture.DataDirectory)!;
            Assert.Equal((fixture.Feed.Sha512, licenseSha, "admin", architecture), (manifest.PackageSha512, manifest.LicenseSha256, manifest.InstalledBy, manifest.Architecture));
            var after = (await JsonAsync(await admin.GetAsync(Url, Ct))).GetProperty("directMl");
            Assert.Equal("1.15.4", after.GetProperty("installed").GetProperty("packageVersion").GetString());
            Assert.False(after.GetProperty("canInstall").GetBoolean());

            var removed = await JsonAsync(await admin.DeleteAsync(Url + "/directml", Ct));
            Assert.True(removed.GetProperty("changed").GetBoolean());
            Assert.False(Directory.Exists(directory));
            Assert.False((await JsonAsync(await admin.DeleteAsync(Url + "/directml", Ct))).GetProperty("changed").GetBoolean());

            Assert.Contains(await AuditAsync("embedding-hardware.directml-downloaded"), a => a.Success && a.Actor == "admin" && a.Details?.Contains("SHA-512 verified", StringComparison.Ordinal) == true
                                                                                           && a.Details?.Contains(licenseSha, StringComparison.Ordinal) == true);
            Assert.Contains(await AuditAsync("embedding-hardware.directml-installed"), a => a.Success && a.Details?.Contains("licence accepted", StringComparison.Ordinal) == true);
            Assert.Contains(await AuditAsync("embedding-hardware.directml-installed"), a => !a.Success);
            Assert.Contains(await AuditAsync("embedding-hardware.directml-removed"), a => a.Success && a.Details?.Contains("removed", StringComparison.Ordinal) == true);
        }
        finally
        {
            Sequential.Release();
        }
    }

    [Fact]
    public async Task A_package_that_does_not_match_the_catalog_is_deleted_and_never_installed()
    {
        await Sequential.WaitAsync(Ct);
        try
        {
            var admin = await fixture.AdminAsync();
            await ResetAsync(admin);
            fixture.Feed.Tampered = true;
            var response = await admin.PostAsync(Url + "/directml/download", null, Ct);
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Contains("SHA-512", await response.Content.ReadAsStringAsync(Ct), StringComparison.Ordinal);
            var downloads = DirectMlRedistributable.DownloadDirectory(fixture.DataDirectory);
            Assert.True(!Directory.Exists(downloads) || Directory.GetFiles(downloads).Length == 0);
            Assert.False(Directory.Exists(DirectMlRedistributable.VersionDirectory(fixture.DataDirectory)));
            Assert.Contains(await AuditAsync("embedding-hardware.directml-downloaded"), a => !a.Success && a.Details?.Contains("SHA-512 mismatch", StringComparison.Ordinal) == true);
        }
        finally
        {
            fixture.Feed.Tampered = false;
            Sequential.Release();
        }
    }

    [Fact]
    public async Task Only_administrators_download_install_or_remove()
    {
        var reader = await fixture.LoginAsync("dml-reader", WebTestFactory.UserPassword);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsync(Url + "/directml/download", null, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.PostAsJsonAsync(Url + "/directml/install", new { licenseAccepted = true, licenseSha256 = "x" }, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await reader.DeleteAsync(Url + "/directml", Ct)).StatusCode);
        var service = ActivatorUtilities.CreateInstance<DirectMlRedistributableService>(fixture.Services.CreateScope().ServiceProvider);
        await Assert.ThrowsAsync<AccessDeniedException>(() => service.DownloadAsync(AccessScope.Anonymous, Ct));
    }

    [Fact]
    public void A_removal_of_a_loaded_redistributable_is_finished_at_the_next_start()
    {
        var data = Path.Combine(fixture.Root, "pending-" + Guid.NewGuid().ToString("N")[..8]);
        var directory = DirectMlRedistributable.VersionDirectory(data);
        Directory.CreateDirectory(directory);
        File.WriteAllText(Path.Combine(directory, "DirectML.dll"), "x");
        File.WriteAllText(Path.Combine(directory, "install.json"), "{}");
        Assert.NotNull(DirectMlRedistributable.InstalledDll(data));
        File.WriteAllText(Path.Combine(DirectMlRedistributable.Root(data), "remove-pending"), "now");
        // Marked for removal: no longer used, and deleted at the start.
        Assert.Null(DirectMlRedistributable.InstalledDll(data));
        DirectMlRedistributable.ApplyPendingRemoval(data);
        Assert.False(Directory.Exists(directory));
        Assert.False(File.Exists(Path.Combine(DirectMlRedistributable.Root(data), "remove-pending")));
    }
}

/// <summary>
/// The real redistributable on real hardware (opt-in: <c>CONTEXTINDEX_TEST_DIRECTML_REDIST=1</c>, a DirectML build on Windows, the package in the
/// NuGet cache, nothing DirectML-related loaded before; run this class alone): installed through the API from a feed that serves the cached
/// microsoft.ai.directml.1.15.4.nupkg, it is loaded from the data directory instead of Windows' own DirectML and a GPU session works with it.
/// </summary>
public sealed class DirectMlRedistributableHardwareTests : IAsyncLifetime
{
    private static readonly string Cached = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".nuget", "packages", "microsoft.ai.directml",
        "1.15.4", "microsoft.ai.directml.1.15.4.nupkg");

    private sealed class Factory(byte[] package) : WebTestFactory
    {
        public FakeNuGetFeed Feed { get; } = new(package);

        protected override IReadOnlyDictionary<string, string?> Settings => new Dictionary<string, string?> { ["ContextIndex:Embeddings:DirectMlFeed"] = FakeNuGetFeed.Index };

        protected override void ConfigureTestServices(IServiceCollection services)
        {
            base.ConfigureTestServices(services);
            services.RemoveAll<IEmbeddingGpuDetector>();
            services.AddSingleton<IEmbeddingGpuDetector, OutdatedDirectMlDetector>();
            services.AddHttpClient(DirectMlRedistributableService.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => Feed);
        }
    }

    private Factory? factory;

    public ValueTask InitializeAsync()
    {
        if (Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_DIRECTML_REDIST") == "1" && File.Exists(Cached)) factory = new Factory(File.ReadAllBytes(Cached));
        return ValueTask.CompletedTask;
    }

    public async ValueTask DisposeAsync()
    {
        if (factory is not null) await factory.DisposeAsync();
    }

    [Fact]
    public async Task The_installed_redistributable_is_loaded_from_the_data_directory_and_runs_a_gpu_session()
    {
        Assert.SkipUnless(factory is not null, "Set CONTEXTINDEX_TEST_DIRECTML_REDIST=1 (the package must be in the NuGet cache).");
        Assert.SkipUnless(OperatingSystem.IsWindows() && EmbeddingGpuSupport.DirectMlProvider, "Needs a DirectML build on Windows.");
        Assert.SkipWhen(DirectMlRuntime.LoadedPath() is not null, "DirectML is loaded already in this process: run this class alone.");
        var ct = TestContext.Current.CancellationToken;
        await factory!.EnsureAdminAsync();
        var admin = await factory.LoginAsync("admin", WebTestFactory.AdminPassword);
        using var download = await admin.PostAsync("/api/v1/admin/embedding-hardware/directml/download", null, ct);
        var body = await download.Content.ReadAsStringAsync(ct);
        Assert.True(download.IsSuccessStatusCode, body);
        var license = JsonDocument.Parse(body).RootElement;
        Assert.Contains("MICROSOFT DIRECTX MACHINE LEARNING", license.GetProperty("licenseText").GetString(), StringComparison.Ordinal);
        Assert.Equal(DirectMlRuntime.PackageSha512, license.GetProperty("packageSha512").GetString());
        using var install = await admin.PostAsJsonAsync("/api/v1/admin/embedding-hardware/directml/install",
            new { licenseAccepted = true, licenseSha256 = license.GetProperty("licenseSha256").GetString() }, ct);
        body = await install.Content.ReadAsStringAsync(ct);
        Assert.True(install.IsSuccessStatusCode, body);
        Assert.False(JsonDocument.Parse(body).RootElement.GetProperty("restartRequired").GetBoolean(), body);

        var installed = Path.Combine(DirectMlRedistributable.VersionDirectory(factory.DataDirectory), DirectMlRuntime.FileName);
        Assert.Equal(Path.GetFullPath(installed), Path.GetFullPath(DirectMlRuntime.LoadedPath()!), ignoreCase: true);
        var library = DirectMlRuntime.Current(installed);
        Assert.Equal((DirectMlSource.Installed, "1.15.4", true), (library.Source, library.Version, library.Sufficient));

        // ONNX Runtime now creates its DirectML device with this DLL: the fp16 model runs on the GPU.
        var dir = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_FP16_MODEL_DIR");
        Assert.SkipWhen(dir is null || !File.Exists(Path.Combine(dir, "model.onnx")), "Set CONTEXTINDEX_TEST_FP16_MODEL_DIR to check a GPU session.");
        var profile = ModelCatalog.CreateDefaultProfile();
        profile.Model = Path.GetFileName(dir!);
        using var provider = new OnnxEmbeddingProvider(profile, Path.GetDirectoryName(dir)!, OnnxEmbeddingProvider.DefaultParallelism,
            new ContextIndex.Infrastructure.Configuration.EmbeddingOptions { Acceleration = ContextIndex.Infrastructure.Configuration.EmbeddingAcceleration.DirectML });
        var vectors = await provider.EmbedAsync(["Bestellungen werden nachts archiviert.", "Orders are archived at night."], ContextIndex.Core.Plugins.EmbeddingPurpose.Passage, ct);
        Assert.Equal(2, vectors.Count);
        Assert.True(provider.UsesGpu, provider.ExecutionStatus);
        TestContext.Current.TestOutputHelper?.WriteLine($"{provider.ExecutionStatus}; DirectML loaded from {DirectMlRuntime.LoadedPath()}");
        Assert.Equal(Path.GetFullPath(installed), Path.GetFullPath(DirectMlRuntime.LoadedPath()!), ignoreCase: true);
    }
}
