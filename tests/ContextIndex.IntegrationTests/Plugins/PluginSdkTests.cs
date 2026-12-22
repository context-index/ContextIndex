// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Text;
using System.Text.Json;
using ContextIndex.Core.Plugins;
using ContextIndex.Infrastructure.Configuration;
using ContextIndex.Infrastructure.Plugins;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.Extensions.Logging.Abstractions;

namespace ContextIndex.IntegrationTests.Plugins;

/// <summary>
/// Plugin SDK compatibility and package integrity: plugins built against the former ContextIndex.Core contract assembly still load
/// (type forwarding), manifests are enforced (API version, host range, declared capabilities), every package file - including
/// .deps.json and the manifest - is covered by the approval and re-checked before activation, and plugin registration is time-bounded.
/// </summary>
public sealed class PluginSdkTests : IDisposable
{
    private readonly string root = TestPaths.NewTempDirectory("ci-plugin-sdk-");
    private string Plugins => Path.Combine(root, "plugins");

    public void Dispose() => TestPaths.TryDeleteDirectory(root);

    private static IEnumerable<MetadataReference> FrameworkReferences() =>
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
        .Where(p => Path.GetFileName(p).StartsWith("System.", StringComparison.Ordinal) || Path.GetFileName(p) is "netstandard.dll" or "mscorlib.dll")
        .Select(p => MetadataReference.CreateFromFile(p));

    private static byte[] Emit(CSharpCompilation compilation)
    {
        using var output = new MemoryStream();
        var result = compilation.Emit(output);
        Assert.True(result.Success, string.Join("\n", result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(20)));
        return output.ToArray();
    }

    /// <summary>
    /// "ContextIndex.Core" as plugins knew it before the SDK existed: the contract sources compiled into an assembly of that name and
    /// version 1.0.0.0. A plugin compiled against it references the contract types in ContextIndex.Core.
    /// </summary>
    private static MetadataReference LegacyCoreReference()
    {
        var sdk = Path.Combine(PluginLoaderTests.FindRepositoryRoot()!, "src", "ContextIndex.Plugins.Sdk");
        var sources = new[] { "Plugins/Analyzers.cs", "Plugins/LinkedProjects.cs", "Plugins/Embeddings.cs", "Plugins/Fragments.cs", "Plugins/PluginEntryPoint.cs", "Plugins/SourceConnectors.cs",
                              "Knowledge/Certainty.cs", "Knowledge/EntityKey.cs", "Knowledge/Extraction.cs", "Knowledge/Kinds.cs", "Text/ChunkBuilder.cs", "Text/LineIndex.cs",
                              "Projects/SourceFolder.cs" }
            // IPluginRegistration.Host (plugin host services) and the Add* methods of later revisions (AddModelPlacementStrategy in 1.1, AddExtension
            // in 1.3, ...) were added later; the former contract did not have them.
            .Select(f => CSharpSyntaxTree.ParseText(System.Text.RegularExpressions.Regex.Replace(
                File.ReadAllText(Path.Combine(sdk, f)).Replace("IPluginHost? Host => null;", "", StringComparison.Ordinal),
                @"void Add\w+\(\w+ \w+\) =>\s*throw new NotSupportedException\([^;]*\);", ""), path: f))
            .Append(CSharpSyntaxTree.ParseText("""
                global using System; global using System.Collections.Generic; global using System.IO; global using System.Linq;
                global using System.Threading; global using System.Threading.Tasks;
                [assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
                """));
        var compilation = CSharpCompilation.Create("ContextIndex.Core", sources, FrameworkReferences(),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        return MetadataReference.CreateFromImage(Emit(compilation));
    }

    private static string LegacyPlugin => PluginSource("legacy-lines");

    /// <summary>A content-analyzer plugin with the given id (written against the contracts as they look in both assemblies).</summary>
    private static string PluginSource(string id) => PluginTemplate.Replace("__ID__", id, StringComparison.Ordinal);

    private const string PluginTemplate = """
        using System.Threading;
        using System.Threading.Tasks;
        using ContextIndex.Core.Knowledge;
        using ContextIndex.Core.Plugins;
        using ContextIndex.Core.Text;

        namespace Legacy;

        public sealed class LegacyPlugin : IContextIndexPlugin
        {
            public string Id => "__ID__";
            public string DisplayName => "Legacy line counter";
            public string Version => "0.9.0";
            public void Register(IPluginRegistration registration) => registration.AddContentAnalyzer(new LineCounter());
        }

        public sealed class LineCounter : IContentAnalyzer
        {
            public string Id => "legacy-lines";
            public string DisplayName => "Lines";
            public string Version => "1";
            public int Priority => 1;
            public bool CanAnalyze(SourceFileDescriptor file) => file.Extension == ".lines";
            public Task<DocumentAnalysis> AnalyzeAsync(AnalysisContext context, SourceFile file, CancellationToken cancellationToken)
            {
                var analysis = new DocumentAnalysis { Title = "lines: " + TextUtilities.SplitLines(file.Content).Length };
                return Task.FromResult(analysis);
            }
        }
        """;

    private PluginPackage DeployAndScan(string folder, string fileName, byte[] assembly, string? manifest = null, IReadOnlyDictionary<string, string>? extraFiles = null)
    {
        var directory = Path.Combine(Plugins, folder);
        Directory.CreateDirectory(directory);
        File.WriteAllBytes(Path.Combine(directory, fileName), assembly);
        if (manifest is not null) File.WriteAllText(Path.Combine(directory, PluginSdk.ManifestFileName), manifest);
        foreach (var (name, content) in extraFiles ?? new Dictionary<string, string>()) File.WriteAllText(Path.Combine(directory, name), content);
        return PluginPackageScanner.Scan(Plugins, NullLogger.Instance).Packages.Single(p => p.RelativePath == $"{folder}/{fileName}");
    }

    private LoadedPlugin Load(PluginPackage package, TimeSpan? timeout = null) =>
        PluginLoader.Load(package, Plugins, new HashSet<string>(), Path.Combine(root, "native"), NullLogger.Instance, timeout);

    private static byte[] CompilePlugin(string assemblyName, string source, params MetadataReference[] contracts) =>
        Emit(CSharpCompilation.Create(assemblyName, [CSharpSyntaxTree.ParseText(source)], FrameworkReferences().Concat(contracts),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable)));

    private static MetadataReference SdkReference => MetadataReference.CreateFromFile(typeof(IContextIndexPlugin).Assembly.Location);

    [Fact]
    public async Task A_plugin_built_against_the_former_core_contract_assembly_still_loads_and_runs()
    {
        var plugin = CompilePlugin("Legacy.Plugin", LegacyPlugin, LegacyCoreReference());
        // The binary references the contracts in ContextIndex.Core, as plugins built before the SDK do.
        using (var pe = new System.Reflection.PortableExecutable.PEReader(new MemoryStream(plugin)))
        {
            var md = System.Reflection.Metadata.PEReaderExtensions.GetMetadataReader(pe);
            Assert.Contains(md.AssemblyReferences, r => md.GetString(md.GetAssemblyReference(r).Name) == "ContextIndex.Core");
            Assert.DoesNotContain(md.AssemblyReferences, r => md.GetString(md.GetAssemblyReference(r).Name) == "ContextIndex.Plugins.Sdk");
        }
        var loaded = Load(DeployAndScan("legacy", "Legacy.Plugin.dll", plugin));
        try
        {
            var analyzer = Assert.Single(loaded.ContentAnalyzers);
            Assert.Equal("legacy-lines", Assert.Single(loaded.Entries).Id);
            var analysis = await analyzer.AnalyzeAsync(new AnalysisContext
            {
                ProjectId = "p", SourceName = "s", SourceKind = Core.Projects.SourceKind.Code, DocumentKey = "k",
            }, new SourceFile("a.lines", ".lines", "1\n2\n3", Core.Projects.SourceKind.Code), CancellationToken.None);
            Assert.Equal("lines: 3", analysis.Title);
        }
        finally
        {
            loaded.Unload();
        }
    }

    [Fact]
    public void Every_contract_type_that_lived_in_core_is_forwarded_to_the_sdk()
    {
        var forwarded = typeof(Core.Versioning.ProductInfo).Assembly.GetForwardedTypes().Select(t => t.FullName).ToHashSet(StringComparer.Ordinal);
        string[] added = ["PluginSdk", "PluginManifest", "PluginManifestReader", "PluginCapabilities", "PluginPublisher", "PluginHostRange", "PluginDependency",
                          "PluginManifestFile", "PluginActivation", "SemanticVersion",
                          // Plugin host services (instance id, protected store, licenses) were added to the SDK only.
                          "IPluginHost", "IPluginProtectedStore", "PluginProtectedValue", "PluginLicenseStates", "PluginLicenseStatus",
                          "PluginHostUnavailableException", "PluginWorkRefusedException",
                          // The model placement contracts (plugin API 1.1) were added to the SDK only.
                          "ModelPlacementApi", "IModelPlacementStrategy", "IInstanceRouter", "IPlacementStatusProvider", "PlacementKinds", "DeviceShare",
                          "PlacementTarget", "PlacementInstance", "PlacementPlan", "PlacementModel", "PlacementDevice", "PlacementCurrentInstance", "DeviceBytes",
                          "PlacementRequest", "PlacementContext", "InstanceLoad", "InstanceRoutingRequest", "PlacementStatusRequest", "PlacementStatusRow",
                          "PlacementSettingTypes", "PlacementSettingChoice", "PlacementSettingField", "PlacementPlanValidator",
                          // The embedding placement contracts (plugin API 1.2) were added to the SDK only.
                          "EmbeddingPlacementApi", "IEmbeddingPlacementStrategy", "EmbeddingPlacementModel", "EmbeddingPlacementSpeed",
                          "EmbeddingDeviceConsistency", "EmbeddingPlacementRequest", "EmbeddingPlacementPlanValidator",
                          // The indexing-engine contracts (plugin API 1.3) were added to the SDK only.
                          "IndexingEngineApi", "IEmbeddingWorkScheduler", "IIndexingProgressObserver", "IndexingResourceSnapshot", "EmbeddingExecutorInfo",
                          "EmbeddingScheduleRequest", "EmbeddingSchedulePlan", "EmbeddingBatchRoutingRequest", "IndexingProgressSnapshot", "IndexingStageSnapshot",
                          "IndexingWorkerSnapshot",
                          // Device pools (indexing-engine contract 2) were added to the SDK only.
                          "IEmbeddingDevicePoolScheduler", "IEmbeddingBatchObserver", "EmbeddingPoolDeviceKinds", "EmbeddingPoolDevice", "EmbeddingDevicePoolRequest",
                          "EmbeddingDevicePoolPlan", "EmbeddingPoolDeviceUse", "EmbeddingPoolDeviceRefusal", "EmbeddingDevicePool", "EmbeddingBatchCompletion",
                          // Execution-provider contract 2 (with the environment names of plugin API 1.6) and plugin requirements/pricing (manifest, store) were added to the SDK only.
                          "ExecutionProviderStates", "ExecutionProviderOffer", "ExecutionProviderComponent", "ExecutionProviderLicense", "ExecutionProviderLibrary",
                          "ExecutionProviderSessionPlan", "ExecutionProviderInstallRequest", "ExecutionProviderInstallProgress", "ExecutionEnvironments", "PluginRequirements",
                          "PluginHardwareRequirement", "PluginPricing", "PluginPricingModels", "PluginHostPlatform", "PluginHostDevice", "PluginPlatformVerdict",
                          "PluginPlatformCompatibility",
                          // Attachments (binary analyzers, text contributors such as OCR) were added to the SDK only.
                          "BinarySourceFile", "BinaryAnalysisLimits", "BinaryDocumentAnalysis", "BinarySkipReasons", "IBinaryContentAnalyzer", "AttachmentAnchor",
                          "IAttachmentTextContributor", "AttachmentTextContribution", "AttachmentTextRegion",
                          // The plugin data store (plugin API 1.6) was added to the SDK only.
                          "IPluginDataStore", "PluginDataKey", "PluginDataValueKind", "PluginDataWrite", "PluginDataEntry", "PluginDataQuery", "PluginDataPage",
                          "PluginDataUsage", "PluginDataUser", "PluginDataLimits", "PluginDataConflictException", "PluginDataQuotaExceededException",
                          "PluginDataReadOnlyException", "PluginDataAccessDeniedException",
                          // Declared permissions (plugin API 1.6) were added to the SDK only.
                          "PluginPermissionDeclarations", "PluginNetworkPermission", "PluginCredentialPermission", "PluginCapabilityPermission",
                          "PluginSensitiveCapabilities", "PluginPermissionKinds", "PluginPermissionStates", "PluginPermissionStatus", "IPluginPermissions",
                          "IPluginCredentials", "PluginSecret", "PluginPermissionDeniedException", "PluginPermissionRules",
                          // The token analytics reader of the savings-report point (plugin API 1.6) was added to the SDK only.
                          "ITokenAnalyticsReader", "TokenAnalyticsFilter", "TokenAnalyticsInfo", "TokenUsageRecordView", "TokenUsageDailyView",
                          "TokenCountingMethods", "TokenEstimationMethods", "TokenClientKinds",
                          // The plugin usage channel (plugin API 1.6) was added to the SDK only.
                          "IPluginUsage", "PluginUsageMeters",
                          // The chat attachment handlers (plugin API 1.10) were added to the SDK only.
                          "ChatAttachmentKinds", "IChatAttachmentHandler", "ChatAttachmentFile", "ChatAttachmentDecision", "ChatAttachmentInput", "ChatAttachmentImage",
                          // Plugin UI project state was added to the SDK in plugin API 1.7.
                          "UiProjectState", "UiProjectIndexingMode", "UiProjectIndexingState",
                          // Linked projects (key lookup, project links; plugin API 1.8) were added to the SDK only.
                          "ILinkedProjects", "NoLinkedProjects", "PluginProjectLink", "PluginProjectLinkKind", "PluginProjectLinkDirection",
                          "LinkedProjectKey", "LinkedProjectKeys",
                          // The device set rates of a pool request (EmbeddingDevicePoolRequest.MeasuredSetRates, optional) were added to the SDK only.
                          "EmbeddingDeviceSetRate"];
        // The generic extension points (plugin API 1.3) were added to the SDK only.
        added = [.. added, .. ExtensionPointContracts];
        var contracts = typeof(IContextIndexPlugin).Assembly.GetExportedTypes().Where(t => !added.Contains(t.Name)).ToList();
        Assert.True(contracts.Count >= 40);
        foreach (var type in contracts) Assert.True(forwarded.Contains(type.FullName), $"{type.FullName} is not forwarded from ContextIndex.Core");
    }

    private static string Manifest(string id = "acme.lines", string min = "0.9.0", string? max = null, int api = PluginSdk.ApiVersion,
        string capabilities = "\"content-analyzer\"", string? files = null, int? minor = null) => $$"""
        {
          "schemaVersion": 1, "id": "{{id}}", "name": "Line counter", "version": "1.0.0", "publisher": { "name": "Acme" }, "license": "MIT",
          "pluginApiVersion": {{api}},{{(minor is null ? "" : $" \"pluginApiMinorVersion\": {minor},")}} "host": { "minVersion": "{{min}}"{{(max is null ? "" : $", \"maxVersion\": \"{max}\"")}} },
          "capabilities": [ {{capabilities}} ], "activation": { "requiresRestart": false }{{(files is null ? "" : ", \"files\": " + files)}}
        }
        """;

    private byte[] CompileSdkPlugin(string id) => CompilePlugin("Acme.Lines", PluginSource(id), SdkReference);

    [Fact]
    public void A_valid_compatible_manifest_is_accepted_and_reported()
    {
        var package = DeployAndScan("acme", "Acme.Lines.dll", CompileSdkPlugin("acme.lines"), Manifest());
        Assert.True(package.HasManifestFile);
        Assert.Empty(package.ManifestErrors);
        Assert.Equal("acme.lines", package.Manifest!.Id);
        // The manifest is one of the approved package files.
        Assert.Contains(package.Dependencies, d => d.Path == "acme/" + PluginSdk.ManifestFileName);
        var loaded = Load(package);
        Assert.Single(loaded.ContentAnalyzers);
        loaded.Unload();
    }

    [Theory]
    [InlineData("99.0.0", null, PluginSdk.ApiVersion, "requires ContextIndex 99.0.0")]
    [InlineData("0.1.0", "0.2.0", PluginSdk.ApiVersion, "below 0.2.0")]
    [InlineData("0.9.0", null, PluginSdk.ApiVersion + 1, "plugin API")]
    public void Incompatible_plugins_are_refused_before_any_plugin_code_runs(string min, string? max, int api, string expected)
    {
        var package = DeployAndScan("acme", "Acme.Lines.dll", CompileSdkPlugin("acme.lines"), Manifest(min: min, max: max, api: api));
        var error = Assert.Throws<PluginLoadException>(() => Load(package));
        Assert.Contains(expected, error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Invalid_manifests_and_undeclared_capabilities_are_refused()
    {
        var invalid = DeployAndScan("bad", "Acme.Lines.dll", CompileSdkPlugin("acme.lines"), "{ \"schemaVersion\": 1, \"id\": \"Not Valid\", \"licenseKey\": \"x\" }");
        Assert.NotEmpty(invalid.ManifestErrors);
        Assert.Contains("invalid", Assert.Throws<PluginLoadException>(() => Load(invalid)).Message, StringComparison.Ordinal);

        TestPaths.TryDeleteDirectory(Plugins);
        var mismatch = DeployAndScan("acme", "Acme.Lines.dll", CompileSdkPlugin("acme.lines"), Manifest(id: "acme.other"));
        Assert.Contains("differs from the plugin's id", Assert.Throws<PluginLoadException>(() => Load(mismatch)).Message, StringComparison.Ordinal);

        TestPaths.TryDeleteDirectory(Plugins);
        var undeclared = DeployAndScan("acme", "Acme.Lines.dll", CompileSdkPlugin("acme.lines"), Manifest(capabilities: "\"diagram-parser\""));
        Assert.Contains("does not declare: content-analyzer", Assert.Throws<PluginLoadException>(() => Load(undeclared)).Message, StringComparison.Ordinal);
    }

    private const string OcrPluginSource = """
        using System.IO;
        using System.Threading;
        using System.Threading.Tasks;
        using ContextIndex.Core.Knowledge;
        using ContextIndex.Core.Plugins;

        namespace Acme;

        public sealed class OcrPlugin : IContextIndexPlugin
        {
            public string Id => "acme.ocr";
            public string DisplayName => "Text recognition";
            public string Version => "1.0.0";
            public void Register(IPluginRegistration registration) => registration.AddContentAnalyzer(new Recognizer());
        }

        public sealed class Recognizer : IAttachmentTextContributor
        {
            public string Id => "acme-ocr";
            public string DisplayName => "OCR";
            public string Version => "1";
            public int Priority => 1;
            public bool CanAnalyze(SourceFileDescriptor file) => file.Extension == ".png";
            public Task<DocumentAnalysis> AnalyzeAsync(AnalysisContext context, SourceFile file, CancellationToken cancellationToken) => Task.FromResult(new DocumentAnalysis());
            public Task<AttachmentTextContribution?> ContributeAsync(AnalysisContext context, BinarySourceFile file, BinaryDocumentAnalysis primary, BinaryAnalysisLimits limits,
                CancellationToken cancellationToken)
            {
                var contribution = new AttachmentTextContribution();
                contribution.Regions.Add(new AttachmentTextRegion("recognized words", null, "0,0,1,1", 0.9));
                return Task.FromResult<AttachmentTextContribution?>(contribution);
            }
        }
        """;

    [Fact]
    public void Attachment_contracts_need_plugin_api_1_5_and_their_capability_and_older_hosts_refuse_them()
    {
        // 1.5 introduced the attachment contracts; newer revisions (1.6: hostVersion and the other 1.6 contracts) keep them.
        Assert.Equal((1, PluginApiRevisions.Current, "1." + PluginApiRevisions.Current), (PluginSdk.ApiVersion, PluginSdk.ApiMinorVersion, PluginSdk.ApiVersionText));
        Assert.True(PluginSdk.ApiMinorVersion >= PluginApiRevisions.Attachments);
        Assert.Equal(PluginApiRevisions.Attachments, PluginCapabilities.RevisionOf(PluginCapabilities.AttachmentText));
        Assert.Equal(PluginApiRevisions.Attachments, PluginCapabilities.RevisionOf(PluginCapabilities.BinaryAnalyzer));
        var assembly = CompilePlugin("Acme.Ocr", OcrPluginSource, SdkReference);

        // Registered without declaring the capability: refused when it loads.
        var undeclared = DeployAndScan("ocr", "Acme.Ocr.dll", assembly, Manifest(id: "acme.ocr", minor: PluginApiRevisions.Attachments));
        Assert.Contains("does not declare: attachment-text", Assert.Throws<PluginLoadException>(() => Load(undeclared)).Message, StringComparison.Ordinal);

        // Declared without the revision: the manifest itself is invalid.
        TestPaths.TryDeleteDirectory(Plugins);
        var old = DeployAndScan("ocr", "Acme.Ocr.dll", assembly, Manifest(id: "acme.ocr", capabilities: "\"content-analyzer\", \"attachment-text\""));
        Assert.Contains(old.ManifestErrors, e => e.Contains("needs plugin API 1.5", StringComparison.Ordinal));

        // Declared properly: this host loads it; a 1.3 host refuses it with a clear verdict.
        TestPaths.TryDeleteDirectory(Plugins);
        var package = DeployAndScan("ocr", "Acme.Ocr.dll", assembly,
            Manifest(id: "acme.ocr", capabilities: "\"content-analyzer\", \"attachment-text\"", minor: PluginApiRevisions.Attachments));
        Assert.Empty(package.ManifestErrors);
        var loaded = Load(package);
        Assert.IsAssignableFrom<IAttachmentTextContributor>(Assert.Single(loaded.ContentAnalyzers));
        loaded.Unload();
        var host = Core.Versioning.SemanticVersion.Parse("0.9.0");
        Assert.Null(PluginManifestReader.CheckCompatibility(package.Manifest!, host, false, PluginSdk.ApiVersion));
        Assert.Equal("The plugin needs plugin API 1.5; this ContextIndex supports plugin API 1.3.",
            PluginManifestReader.CheckCompatibility(package.Manifest!, host, false, PluginSdk.ApiVersion, PluginApiRevisions.ExtensionPoints));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9)]
    public void A_plugin_of_an_earlier_revision_still_loads_on_plugin_api_1_10_and_a_newer_one_is_refused(int revision)
    {
        // 1.8 only adds members to the analyzer contexts and to UiRequest; 1.9 only adds the Git mode ClientSync and the index run trigger
        // client-sync, 1.10 only the chat-attachments point: a 1.9 plugin (or any earlier one) needs no change.
        Assert.Equal(10, PluginSdk.ApiMinorVersion);
        var package = DeployAndScan("acme", "Acme.Lines.dll", CompileSdkPlugin("acme.lines"), Manifest(minor: revision));
        Assert.Empty(package.ManifestErrors);
        var loaded = Load(package);
        Assert.Single(loaded.ContentAnalyzers);
        loaded.Unload();
        var host = Core.Versioning.SemanticVersion.Parse("0.9.0");
        Assert.Null(PluginManifestReader.CheckCompatibility(package.Manifest!, host, false, PluginSdk.ApiVersion));
        // A manifest of the next revision is refused by this host.
        TestPaths.TryDeleteDirectory(Plugins);
        var next = DeployAndScan("next", "Acme.Lines.dll", CompileSdkPlugin("acme.lines"), Manifest(minor: 11));
        Assert.Equal("The plugin needs plugin API 1.11; this ContextIndex supports plugin API 1.10.",PluginManifestReader.CheckCompatibility(next.Manifest!, host, false, PluginSdk.ApiVersion));
    }

    [Fact]
    public void Declared_file_hashes_must_match_the_package()
    {
        var assembly = CompileSdkPlugin("acme.lines");
        var hash = PluginLoader.Hash(assembly);
        var good = DeployAndScan("acme", "Acme.Lines.dll", assembly, Manifest(files: $"[{{ \"path\": \"Acme.Lines.dll\", \"sha256\": \"{hash}\" }}]"));
        Assert.Empty(good.ManifestErrors);

        TestPaths.TryDeleteDirectory(Plugins);
        var wrong = DeployAndScan("acme", "Acme.Lines.dll", assembly, Manifest(files: $"[{{ \"path\": \"Acme.Lines.dll\", \"sha256\": \"{new string('0', 64)}\" }}]"),
            new Dictionary<string, string> { ["Acme.Lines.deps.json"] = "{}" });
        Assert.Contains(wrong.ManifestErrors, e => e.Contains("does not match", StringComparison.Ordinal));
        Assert.Contains(wrong.ManifestErrors, e => e.Contains("Acme.Lines.deps.json is part of the package but not declared", StringComparison.Ordinal));
    }

    [Fact]
    public void A_changed_deps_json_invalidates_the_approval_and_is_caught_again_before_activation()
    {
        var assembly = CompileSdkPlugin("acme.lines");
        var deps = new Dictionary<string, string> { ["Acme.Lines.deps.json"] = "{ \"runtimeTarget\": { \"name\": \".NETCoreApp,Version=v10.0\" } }" };
        var scanned = DeployAndScan("acme", "Acme.Lines.dll", assembly, extraFiles: deps);
        Assert.Contains(scanned.Dependencies, d => d.Path == "acme/Acme.Lines.deps.json");
        var approval = new PluginApproval
        {
            PluginId = "acme.lines", RelativePath = scanned.RelativePath, Sha256 = scanned.Sha256, ManifestSha256 = scanned.ManifestSha256,
            Dependencies = scanned.Dependencies, ApprovedBy = "admin",
        };
        var runtime = new PluginRuntime(new PluginOptions { Enabled = true }, Plugins, Path.Combine(root, "native"), NullLogger.Instance, isDevelopment: true);
        Assert.True(runtime.Evaluate(scanned, [approval]).IsApproved);

        // Tampering after the approval: a new scan no longer matches it.
        File.WriteAllText(Path.Combine(Plugins, "acme", "Acme.Lines.deps.json"), "{ \"libraries\": { \"Evil/1.0.0\": { \"type\": \"project\" } } }");
        var rescanned = PluginPackageScanner.Scan(Plugins, NullLogger.Instance).Packages.Single();
        var evaluation = runtime.Evaluate(rescanned, [approval]);
        Assert.False(evaluation.IsApproved);
        Assert.Contains("changed acme/Acme.Lines.deps.json", evaluation.ChangeDetail, StringComparison.Ordinal);

        // Tampering between the scan and the activation: the loader re-checks every package file.
        var error = Assert.Throws<PluginLoadException>(() => Load(scanned));
        Assert.Contains("Acme.Lines.deps.json changed or disappeared", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_plugin_that_hangs_in_register_does_not_block_activation_forever()
    {
        var source = LegacyPlugin.Replace("public void Register(IPluginRegistration registration) => registration.AddContentAnalyzer(new LineCounter());",
            "public void Register(IPluginRegistration registration) { System.Threading.Thread.Sleep(8000); registration.AddContentAnalyzer(new LineCounter()); }",
            StringComparison.Ordinal);
        Assert.Contains("Sleep(8000)", source, StringComparison.Ordinal);
        var package = DeployAndScan("slow", "Slow.Plugin.dll", CompilePlugin("Slow.Plugin", source, SdkReference));
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var error = Assert.Throws<PluginLoadException>(() => Load(package, TimeSpan.FromSeconds(1)));
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(6), watch.Elapsed.ToString());
        Assert.Contains("did not finish within 1 s", error.Message, StringComparison.Ordinal);
        Assert.Contains("may still be running", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void The_sample_plugin_ships_a_valid_manifest()
    {
        var root = PluginLoaderTests.FindRepositoryRoot()!;
        var manifest = PluginManifestReader.Parse(File.ReadAllBytes(Path.Combine(root, "samples", "ContextIndex.Samples.ProtoAnalyzer", PluginSdk.ManifestFileName)), out var error);
        Assert.Null(error);
        Assert.Empty(PluginManifestReader.Validate(manifest!));
        Assert.Equal("sample-proto", manifest!.Id);
        Assert.Null(PluginManifestReader.CheckCompatibility(manifest, Core.Versioning.ProductInfo.Current.Semantic, Core.Versioning.ProductInfo.Current.IsDevelopmentBuild,
            PluginSdk.ApiVersion));
        _ = JsonSerializer.Serialize(manifest);
        _ = Encoding.UTF8;
    }

    /// <summary>The sample plugins declare host.minVersion 0.9.0 and must load on the first release (0.9.0-beta.1) and on 0.9.0 dev builds.</summary>
    [Theory]
    [InlineData("ContextIndex.Samples.ProtoAnalyzer", "0.9.0-beta.1", false)]
    [InlineData("ContextIndex.Samples.ProtoAnalyzer", "0.9.0-dev+0123456789ab", true)]
    [InlineData("ContextIndex.Samples.LicensedAnalyzer", "0.9.0-beta.1", false)]
    [InlineData("ContextIndex.Samples.LicensedAnalyzer", "0.9.0-dev+0123456789ab", true)]
    public void The_sample_plugins_load_on_the_beta_and_on_development_builds(string sample, string host, bool development)
    {
        var root = PluginLoaderTests.FindRepositoryRoot()!;
        var manifest = PluginManifestReader.Parse(File.ReadAllBytes(Path.Combine(root, "samples", sample, PluginSdk.ManifestFileName)), out var error);
        Assert.Null(error);
        Assert.Empty(PluginManifestReader.Validate(manifest!));
        Assert.Equal("0.9.0", manifest!.Host!.MinVersion);
        Assert.Null(PluginManifestReader.CheckCompatibility(manifest, Core.Versioning.SemanticVersion.Parse(host), development, PluginSdk.ApiVersion));
    }

    [Fact]
    public void A_plugin_with_minVersion_0_9_0_loads_on_this_development_build()
    {
        var package = DeployAndScan("acme", "Acme.Lines.dll", CompileSdkPlugin("acme.lines"), Manifest(min: "0.9.0"));
        Assert.Empty(package.ManifestErrors);
        Assert.True(Core.Versioning.ProductInfo.Current.Semantic.IsPrerelease);
        var loaded = Load(package);
        Assert.Single(loaded.ContentAnalyzers);
        loaded.Unload();
    }

    /// <summary>The contracts of the generic extension points (plugin API 1.3) and the instance observer of placement strategies: SDK only.</summary>
    private static readonly string[] ExtensionPointContracts =
    [
        "PluginApiRevisions",
        "IPluginExtension",
        "ExtensionCardinality",
        "PluginExtensionPoint",
        "PluginExtensionPoints",
        "ExtensionAuditChange",
        // The search reranker (plugin API 1.6).
        "ISearchReranker",
        "SearchRerankLimits",
        "SearchRerankRequest",
        "SearchRerankCandidate",
        "SearchRerankResult",
        "SearchRerankedCandidate",
        "SearchRerankDevice",
        "ISearchRerankResources",
        "IMcpToolProvider",
        "McpToolScopes",
        "McpToolEffect",
        "McpToolDefinition",
        "McpCaller",
        "McpToolCall",
        "McpToolOutcome",
        "IVectorSpaceBuilder",
        "VectorSpaceStates",
        "VectorSpaceVersionInfo",
        "VectorSpaceBuildRequest",
        "IVectorSpaceBuildHost",
        "INpuAccelerationPack",
        "NpuPackRequest",
        "NpuPackProviderStates",
        "NpuPackProvider",
        "NpuPackDetection",
        "NpuSessionRequest",
        "NpuSessionDescription",
        "ITopBarIndicatorProvider",
        "TopBarDevice",
        "TopBarIndicatorRequest",
        "TopBarFigure",
        "TopBarIndicatorResult",
        "TopBarBuiltInFigures",
        "TopBarSettingKinds",
        "TopBarSettingOption",
        "TopBarSettingField",
        "TopBarSettingsForm",
        // The UI contribution points (plugin API 1.6).
        "UiContributionKinds",
        "UiSlots",
        "UiAudiences",
        "UiSettingsScopes",
        "UiTones",
        "UiIcons",
        "UiContribution",
        "UiTheme",
        "UiRequest",
        "UiAvailability",
        "IUiContributionProvider",
        "UiContent",
        "UiBlock",
        "UiHeading",
        "UiText",
        "UiStats",
        "UiStat",
        "UiTable",
        "UiBars",
        "UiBar",
        "UiCallout",
        "UiLink",
        "UiButtons",
        "UiButton",
        "UiFigure",
        "UiActionResult",
        // Additions within plugin API 1.6: downloads, settings field limits, the request of GetContributions, display names of the token
        // analytics and the notification-types point.
        "UiContributionsRequest",
        "UiDownload",
        "UiDownloads",
        "TopBarSettingLimits",
        "TokenNameQuery",
        "TokenAnalyticsNames",
        "INotificationTypeProvider",
        "PluginNotificationType",
        "PluginNotificationText",
        "PluginNotificationGroups",
        "PluginNotificationChannels",
        "PluginNotificationSeverities",
        "PluginNotificationLimits",
        "IPluginNotifications",
        "PluginNotification",
        "PluginNotificationResult",
        "IEmbeddingCacheProvider",
        "EmbeddingCacheKey",
        "EmbeddingCacheEntry",
        "IVectorSearchBackend",
        "VectorBackendReadiness",
        "VectorSearchTarget",
        "VectorSearchQuery",
        "VectorSearchHit",
        "StoredVector",
        "IVectorSource",
        "IExecutionProviderPack",
        "ExecutionDevice",
        "ExecutionProviderDetectionRequest",
        "ExecutionProviderDetection",
        "EmbeddingSessionRequest",
        "ExecutionProviderResult",
        "ChatBackendRequest",
        "ChatNativeBackend",
        "IBrandingProvider",
        "BrandingProfile",
        "BrandingImage",
        "EmailBranding",
        "SignInBranding",
        "IIndexingSchedulePolicy",
        "ScheduledRun",
        "IndexingAdmissionRequest",
        "IndexingAdmission",
        "IIndexRunObserver",
        "IndexRunMetrics",
        "IProjectPartitioner",
        "ProjectPartitionRequest",
        "ProjectPartitionProposal",
        "ProjectCompositionInfo",
        "IFeatureMapProvider",
        "FeatureMapRequest",
        "FeatureMap",
        "FeatureGroupKinds",
        "FeatureGroup",
        "FeatureItem",
        "FeatureReference",
        "FeatureSearchRequest",
        "FeatureSearchHit",
        "IKnowledgeGraphReader",
        "GraphProject",
        "GraphEntityQuery",
        "GraphEntity",
        "GraphRelationQuery",
        "GraphRelation",
        "GraphDocumentQuery",
        "GraphDocument",
        "ISavingsReportProvider",
        "SavingsFact",
        "IInstanceLifecycleObserver",
        "InstanceLifecycleKinds",
        "InstanceLifecycleEvent",
    ];
}
