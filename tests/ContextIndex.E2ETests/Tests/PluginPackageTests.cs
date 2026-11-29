using System.Text;
using System.Text.RegularExpressions;
using ContextIndex.Core.Plugins;
using ContextIndex.E2ETests.Infrastructure;
using ContextIndex.Plugins.Licensing;
using ContextIndex.Plugins.Signing;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>Plugin loading enabled, no plugins installed: packages are uploaded through the UI.</summary>
public sealed class PackageServerFixture : PluginConfigurationFixture
{
    protected override AppServerOptions Options => new()
    {
        ConfigureServices = base.Options.ConfigureServices,
        Settings = new Dictionary<string, string?> { ["ContextIndex:Plugins:Enabled"] = "true", ["ContextIndex:Plugins:PackageInstallAvailable"] = "true" },
    };
}

/// <summary>Plugin packages built in the test (Roslyn); publisher keys are generated per run and never stored.</summary>
internal static class E2EPackages
{
    public static byte[] Compile(string assemblyName, string source, params string[] extraReferences)
    {
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Where(p => Path.GetFileName(p).StartsWith("System.", StringComparison.Ordinal) || Path.GetFileName(p) is "netstandard.dll" or "mscorlib.dll")
            .Append(typeof(IContextIndexPlugin).Assembly.Location).Concat(extraReferences).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(p => MetadataReference.CreateFromFile(p));
        var compilation = CSharpCompilation.Create(assemblyName,
            [CSharpSyntaxTree.ParseText(source), CSharpSyntaxTree.ParseText("global using System; global using System.IO; global using System.Linq; global using System.Collections.Generic; global using System.Threading; global using System.Threading.Tasks;")],
            references, new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable, deterministic: true));
        using var output = new MemoryStream();
        var result = compilation.Emit(output);
        Assert.True(result.Success, string.Join("\n", result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error)));
        return output.ToArray();
    }

    public static string LinesPlugin(string version) => $$"""
        using ContextIndex.Core.Knowledge;
        using ContextIndex.Core.Plugins;
        namespace Acme;
        public sealed class LinesPlugin : IContextIndexPlugin
        {
            public string Id => "acme.lines";
            public string DisplayName => "Acme line analyzer";
            public string Version => "{{version}}";
            public void Register(IPluginRegistration registration) => registration.AddContentAnalyzer(new LinesAnalyzer());
        }
        public sealed class LinesAnalyzer : IContentAnalyzer
        {
            public string Id => "acme-lines";
            public string DisplayName => "Acme lines";
            public string Version => "{{version}}";
            public int Priority => 100;
            public bool CanAnalyze(SourceFileDescriptor file) => file.Extension == ".lines";
            public Task<DocumentAnalysis> AnalyzeAsync(AnalysisContext context, SourceFile file, CancellationToken cancellationToken) => Task.FromResult(new DocumentAnalysis());
        }
        """;

    public static string Manifest(string id, string name, string version) => $$"""
        { "schemaVersion": 1, "id": "{{id}}", "name": "{{name}}", "version": "{{version}}", "publisher": { "name": "Acme Ltd" }, "license": "MIT",
          "pluginApiVersion": 1, "host": { "minVersion": "0.9.0" }, "capabilities": [ "content-analyzer" ] }
        """;

    public static string Pack(string directory, string name, IReadOnlyDictionary<string, byte[]> files, PackageSigningKey? key = null)
    {
        var folder = Path.Combine(directory, name + "-src");
        Directory.CreateDirectory(folder);
        foreach (var (path, content) in files) File.WriteAllBytes(Path.Combine(folder, path), content);
        var package = Path.Combine(directory, name + ".cipkg");
        using (var output = File.Create(package)) PluginPackageBuilder.Create(folder, output, key);
        return package;
    }

    public static string LinesPackage(string directory, string version) => Pack(directory, "acme-lines-" + version, new Dictionary<string, byte[]>
    {
        ["Acme.Lines.dll"] = Compile("Acme.Lines", LinesPlugin(version)),
        ["contextindex-plugin.json"] = Encoding.UTF8.GetBytes(Manifest("acme.lines", "Acme line analyzer", version)),
    });

    /// <summary>The licensed sample (samples/ContextIndex.Samples.LicensedAnalyzer) compiled with a key generated for this run.</summary>
    public static string LicensedPackage(string directory, PublisherKeyPair publisher)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (!File.Exists(Path.Combine(root.FullName, "ContextIndex.sln"))) root = root.Parent!;
        var sample = Path.Combine(root.FullName, "samples", "ContextIndex.Samples.LicensedAnalyzer");
        var source = File.ReadAllText(Path.Combine(sample, "LicensedGherkinPlugin.cs"))
            .Replace("internal const string PublisherPublicKey = \"\";", $"internal const string PublisherPublicKey = \"{publisher.PublicKey}\";", StringComparison.Ordinal);
        var licensing = typeof(LicenseGuard).Assembly.Location;
        return Pack(directory, "licensed", new Dictionary<string, byte[]>
        {
            ["ContextIndex.Samples.LicensedAnalyzer.dll"] = Compile("ContextIndex.Samples.LicensedAnalyzer", source, licensing),
            ["ContextIndex.Plugins.Licensing.dll"] = File.ReadAllBytes(licensing),
            ["contextindex-plugin.json"] = File.ReadAllBytes(Path.Combine(sample, "contextindex-plugin.json")),
        }, new PackageSigningKey(publisher.PrivateKeyPem, "Sample Publisher"));
    }
}

/// <summary>
/// Administration → Plugins as an administrator uses it: upload a package (drag &amp; drop zone / file picker), the unverified
/// publisher warning and the package policy, approval and activation without a restart, a hot update, removal, trusted
/// publisher keys, a signed licensed plugin and its license upload. Screenshots of both themes with CONTEXTINDEX_E2E_SCREENSHOTS.
/// </summary>
public sealed class PluginPackageUiTests(PackageServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<PackageServerFixture>(fixture, playwright), IClassFixture<PackageServerFixture>
{
    private readonly string work = Path.Combine(Path.GetTempPath(), "ci-e2e-pkg-" + Guid.NewGuid().ToString("N")[..8]);

    private ILocator CardOf(string id) => Page.Locator("[data-testid=plugin-card]").Filter(new() { Has = Page.Locator($"text={id}") });

    /// <summary>Opens a row's details (Plugin assemblies lists compact rows; verification, versions and the licence are in the details).</summary>
    private async Task ExpandAsync(ILocator card)
    {
        await card.GetByTestId("plugin-expand").ClickAsync();
        await Page.Locator("#plugin-tab-technical").ClickAsync();
        await Expect(Page.GetByTestId("plugin-details")).ToBeVisibleAsync();
    }

    private async Task OpenUploadAsync()
    {
        await GotoAsync("/admin/plugins");
        await Page.GetByTestId("plugin-upload-open").ClickAsync();
    }
    private ILocator Upload => Page.GetByTestId("plugin-upload-input");
    private ILocator Registry => Page.Locator("[data-testid=analyzer-registry] tbody tr");

    private async Task ScreenshotAsync(string name)
    {
        var directory = Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS");
        if (string.IsNullOrEmpty(directory)) return;
        Directory.CreateDirectory(directory);
        await Page.SetViewportSizeAsync(1440, 2400);
        foreach (var theme in new[] { "light", "dark" })
        {
            await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
            await Page.WaitForTimeoutAsync(400);
            await Page.ScreenshotAsync(new PageScreenshotOptions { Path = Path.Combine(directory, $"plugins-{name}-{theme}.png") });
        }
    }

    private async Task ApproveInDialogAsync(string id)
    {
        var dialog = Page.Locator("[data-testid=plugin-approve-dialog]");
        await Expect(dialog).ToBeVisibleAsync();
        if (await dialog.GetByTestId("plugin-reviewed").CountAsync() > 0)
            await dialog.GetByTestId("plugin-reviewed").CheckAsync();
        else await dialog.GetByTestId("plugin-confirm-id").FillAsync(id);
        await Page.GetByTestId("plugin-approve-confirm").ClickAsync();
        // Updating a loaded plugin also waits for the old version to unload.
        var done = Page.GetByTestId("plugin-approve-done");
        await Expect(done).ToBeVisibleAsync(new() { Timeout = 60_000 });
        await done.ClickAsync();
        await Expect(dialog).ToBeHiddenAsync();
    }

    [Fact]
    public async Task The_supported_languages_show_the_analysis_level_analyzer_and_features_on_this_machine()
    {
        await GotoAsync("/admin/settings?tab=code-extensions");
        var languages = Page.Locator("[data-testid=supported-languages]");
        ILocator Row(string id) => languages.Locator("tbody tr").Filter(new() { Has = Page.Locator($"[data-language={id}]") });
        await Expect(Page.GetByTestId("tree-sitter-status")).ToHaveAttributeAsync("data-state", "active");
        await Expect(Page.GetByTestId("tree-sitter-status")).ToContainTextAsync("Tree-sitter active");

        var python = Row("python");
        await Expect(python).ToContainTextAsync("Python");
        await Expect(python).ToContainTextAsync("Syntax (Tree-sitter)");
        await Expect(python).ToContainTextAsync("tree-sitter, tree-sitter-calls");
        await Expect(python).ToContainTextAsync("tree-sitter-python");
        await Expect(python.Locator("[data-feature=cross-file-calls]")).ToHaveTextAsync("Calls between files");
        await Expect(python).ToContainTextAsync(".py");
        await Expect(Row("rust").GetByTestId("language-level")).ToHaveAttributeAsync("data-tree-sitter", "Active");
        await Expect(Row("vue")).ToContainTextAsync("Syntax (Tree-sitter)");

        var kotlin = Row("kotlin");
        await Expect(kotlin).ToContainTextAsync("Structural");
        await Expect(kotlin.Locator("[data-feature=declarations]")).ToBeVisibleAsync();
        await Expect(kotlin.Locator("[data-feature=calls]")).ToHaveCountAsync(0);
        await Expect(Row("csharp")).ToContainTextAsync("Compiler (Roslyn/ScriptDom)");
        await Expect(Row("yaml")).ToContainTextAsync("Chunks only");
        await Expect(languages.GetByTestId("language-fallback")).ToHaveCountAsync(0);
        await Expect(Page.GetByTestId("supported-languages-settings")).ToHaveAttributeAsync("href", "admin/settings#settings-code-extensions");

        // Screenshots of the table in English and Arabic, both themes (CONTEXTINDEX_E2E_SCREENSHOTS).
        var directory = Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS");
        if (string.IsNullOrEmpty(directory)) return;
        Directory.CreateDirectory(directory);
        await Page.SetViewportSizeAsync(1440, 3400);
        foreach (var culture in new[] { "en", "ar" })
        {
            await GotoAsync($"/culture/set?culture={culture}&returnUrl=%2Fadmin%2Fsettings");
            await Expect(Page.GetByTestId("tree-sitter-status")).ToBeVisibleAsync();
            foreach (var theme in new[] { "light", "dark" })
            {
                await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
                await Page.WaitForTimeoutAsync(400);
                await languages.ScreenshotAsync(new LocatorScreenshotOptions { Path = Path.Combine(directory, $"supported-languages-{culture}-{theme}.png") });
            }
        }
        await GotoAsync("/culture/set?culture=en&returnUrl=%2Fadmin%2Fsettings");
    }

    [Fact]
    public async Task A_package_is_uploaded_approved_updated_and_removed_without_a_restart()
    {
        Directory.CreateDirectory(work);
        await GotoAsync("/admin/plugins");
        await Page.GetByTestId("plugin-upload-open").ClickAsync();
        await Expect(Page.GetByTestId("plugin-install")).ToContainTextAsync("Drop a plugin package (.cipkg) here");
        await Expect(Page.GetByTestId("plugin-instance-id")).ToHaveTextAsync(new Regex("^[0-9a-f-]{36}$"));
        var policy = Page.GetByTestId("plugin-policy-unverified");

        // Unsigned packages are refused while only trusted publishers are allowed.
        AllowConsoleError("Validation failed");
        await Upload.SetInputFilesAsync(E2EPackages.LinesPackage(work, "1.0.0"));
        await Expect(Page.GetByTestId("plugin-upload-error")).ToContainTextAsync("not signed");
        // Only this test's plugin: the other test of the class (shared server) may already have installed its own plugin.
        await Expect(CardOf("acme.lines")).ToHaveCountAsync(0);

        // Allowing unverified packages asks for confirmation and shows a warning.
        await Page.Keyboard.PressAsync("Escape");
        await GotoAsync("/admin/plugins/settings");
        await Expect(policy).Not.ToBeCheckedAsync();
        await policy.CheckAsync();
        await ConfirmDialogAsync("Allow");
        await ExpectSnackbarAsync("The package policy was saved.");
        await Expect(Page.GetByTestId("plugin-policy-warning")).ToBeVisibleAsync();

        // Upload: installed but not running; the approval dialog opens with the unverified-publisher warning.
        // (A new file name: browsers do not report choosing the same file again as a change.)
        var retry = Path.Combine(work, "acme-lines-1.0.0-retry.cipkg");
        File.Copy(Path.Combine(work, "acme-lines-1.0.0.cipkg"), retry);
        await OpenUploadAsync();
        await Upload.SetInputFilesAsync(retry);
        await ExpectSnackbarAsync("acme.lines 1.0.0 was installed.");
        await Expect(Page.GetByTestId("plugin-approve-unverified")).ToContainTextAsync("not verified");
        await ScreenshotAsync("approve-unverified");
        await ApproveInDialogAsync("acme.lines");
        await ExpectSnackbarAsync("The plugin is active.");
        var card = CardOf("acme.lines");
        await Expect(card.GetByTestId("plugin-status")).ToHaveTextAsync("In use");
        await ExpandAsync(card);
        await Expect(Page.GetByTestId("plugin-verification")).ToHaveTextAsync("Unsigned – unverified publisher");
        await Expect(Page.GetByTestId("plugin-unverified-warning")).ToBeVisibleAsync();
        await GotoAsync("/admin/settings?tab=code-extensions");
        await Expect(Registry.Filter(new() { HasText = "acme-lines" })).ToContainTextAsync("1.0.0");

        // Update: version 1 keeps running until version 2 is approved, then the switch happens without a restart.
        await OpenUploadAsync();
        await Upload.SetInputFilesAsync(E2EPackages.LinesPackage(work, "2.0.0"));
        await ExpectSnackbarAsync("Version 2.0.0 of acme.lines was installed.");
        await Page.Locator("dialog[open]").GetByRole(AriaRole.Button, new() { Name = "Cancel" }).ClickAsync();
        await Expect(card.GetByTestId("plugin-status")).ToHaveTextAsync("Update installed – approve to switch");
        await ExpandAsync(card);
        await Expect(Page.GetByTestId("plugin-active-version")).ToHaveTextAsync("1.0.0");
        await GotoAsync("/admin/settings?tab=code-extensions");
        await Expect(Registry.Filter(new() { HasText = "acme-lines" })).ToContainTextAsync("1.0.0");
        await GotoAsync("/admin/plugins");
        await ScreenshotAsync("update-available");
        await card.GetByTestId("plugin-approve").ClickAsync();
        await Expect(Page.Locator("[data-testid=plugin-approve-dialog]")).ToContainTextAsync("Version 1.0.0 keeps running until this update is approved");
        await ApproveInDialogAsync("acme.lines");
        await ExpectSnackbarAsync("updated to version 2.0.0 without a restart");
        await Expect(card.GetByTestId("plugin-status")).ToHaveTextAsync("In use");
        await GotoAsync("/admin/settings?tab=code-extensions");
        await Expect(Registry.Filter(new() { HasText = "acme-lines" })).ToContainTextAsync("2.0.0");

        await GotoAsync("/admin/plugins");
        // Remove (in the row's menu): deactivated and deleted at runtime.
        await card.GetByTestId("plugin-actions").ClickAsync();
        await card.GetByTestId("plugin-uninstall").ClickAsync();
        await ConfirmDialogAsync("Remove");
        await ExpectSnackbarAsync("acme.lines was removed without a restart.");
        await Expect(CardOf("acme.lines")).ToHaveCountAsync(0);
        await GotoAsync("/admin/settings?tab=code-extensions");
        await Expect(Registry.Filter(new() { HasText = "acme-lines" })).ToHaveCountAsync(0);
        Assert.False(Directory.Exists(Path.Combine(Server.DataDirectory, "plugins", "acme.lines")));

        await GotoAsync("/admin/plugins/settings");
        await policy.UncheckAsync();
        await ExpectSnackbarAsync("The package policy was saved.");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task A_signed_licensed_plugin_from_a_trusted_publisher_is_installed_and_licensed()
    {
        Directory.CreateDirectory(work);
        var publisher = PublisherKeys.Generate();
        await GotoAsync("/admin/plugins/settings");

        // Trust the publisher: the fingerprint has to be confirmed.
        await Page.GetByTestId("plugin-publisher-add").ClickAsync();
        var dialog = Page.Locator("[data-testid=plugin-publisher-dialog]");
        await Expect(dialog).ToBeVisibleAsync();
        await Page.Locator("[data-testid=plugin-publisher-name] input, input[data-testid=plugin-publisher-name]").First.FillAsync("Sample Publisher");
        var key = Page.Locator("[data-testid=plugin-publisher-key] textarea, textarea[data-testid=plugin-publisher-key]").First;
        await key.FillAsync(publisher.PublicKey);
        await key.BlurAsync();
        await Expect(Page.GetByTestId("plugin-publisher-preview")).ToContainTextAsync(PublisherKeys.FormatFingerprint(publisher.Fingerprint));
        var expected = Page.Locator("[data-testid=plugin-publisher-expected] input, input[data-testid=plugin-publisher-expected]").First;
        await expected.FillAsync(new string('0', 64));
        AllowConsoleError("Validation failed");
        await Page.GetByTestId("plugin-publisher-confirm").ClickAsync();
        await Expect(dialog).ToContainTextAsync("does not match the key");
        await expected.FillAsync(PublisherKeys.FormatFingerprint(publisher.Fingerprint));
        await Page.GetByTestId("plugin-publisher-confirm").ClickAsync();
        await ExpectSnackbarAsync("The publisher key is trusted.");
        await Expect(Page.GetByTestId("plugin-publisher-fingerprint")).ToHaveTextAsync(PublisherKeys.FormatFingerprint(publisher.Fingerprint));

        // A signed package of a trusted publisher installs although unverified packages are not allowed.
        await OpenUploadAsync();
        var instance = (await Page.GetByTestId("plugin-instance-id").TextContentAsync())!.Trim();
        await Upload.SetInputFilesAsync(E2EPackages.LicensedPackage(work, publisher));
        await ExpectSnackbarAsync("sample-licensed-gherkin 1.0.0 was installed.");
        var approveDialog = Page.Locator("[data-testid=plugin-approve-dialog]");
        await Expect(approveDialog).ToContainTextAsync("Verified publisher");
        await Expect(approveDialog).ToContainTextAsync("Sample Publisher");
        await Expect(Page.GetByTestId("plugin-approve-unverified")).ToHaveCountAsync(0);
        await ApproveInDialogAsync("sample-licensed-gherkin");
        var card = CardOf("sample-licensed-gherkin");
        await Expect(card.GetByTestId("plugin-status")).ToHaveAttributeAsync("data-lifecycle", "needs-licence");
        await Expect(card.GetByTestId("plugin-verification-chip")).ToHaveTextAsync("Sample Publisher");
        await ExpandAsync(card);
        await Expect(Page.GetByTestId("plugin-verification")).ToHaveTextAsync("Verified publisher");
        // Shortened in the details; the full fingerprint is its data-value (and what its copy button copies).
        await Expect(Page.GetByTestId("plugin-fingerprint")).ToHaveAttributeAsync("data-value", PublisherKeys.FormatFingerprint(publisher.Fingerprint));

        // A license for another installation is installed but reported by the plugin.
        await Page.Locator("#plugin-tab-licence").ClickAsync();

        await Expect(Page.GetByTestId("plugin-license-state")).ToHaveTextAsync("No license");

        LicensePayload Payload(string bound) => new()
        {
            LicenseId = "LIC-E2E-" + Guid.NewGuid().ToString("N")[..6], PluginId = "sample-licensed-gherkin", Licensee = "Example GmbH", InstanceId = bound,
            IssuedAt = DateTimeOffset.UtcNow.AddDays(-1), ExpiresAt = DateTimeOffset.UtcNow.AddDays(90), GraceDays = 14, Features = ["scenarios"],
        };
        var foreign = Path.Combine(work, "foreign.cilic");
        await File.WriteAllBytesAsync(foreign, LicenseIssuer.Issue(Payload(Guid.NewGuid().ToString()), publisher.PrivateKeyPem));
        await Page.GetByTestId("plugin-license-upload").Locator("input[type=file]").SetInputFilesAsync(foreign);
        await ExpectSnackbarAsync("The license file was installed.");
        await Expect(Page.GetByTestId("plugin-license-state")).ToHaveTextAsync("Other installation");
        await Expect(Page.GetByTestId("plugin-license-message")).ToContainTextAsync("existing data and index results are kept");
        await ScreenshotAsync("license-wrong-installation");

        // The license for this installation: valid immediately, no restart.
        var valid = Path.Combine(work, "valid.cilic");
        await File.WriteAllBytesAsync(valid, LicenseIssuer.Issue(Payload(instance), publisher.PrivateKeyPem));
        await Page.GetByTestId("plugin-license-upload").Locator("input[type=file]").SetInputFilesAsync(valid);
        await Expect(Page.GetByTestId("plugin-license-state")).ToHaveTextAsync("Valid");
        await Expect(Page.GetByTestId("plugin-license-licensee")).ToHaveTextAsync("Example GmbH");
        await Expect(Page.GetByTestId("plugin-license")).ToContainTextAsync(instance);
        await Expect(Page.GetByTestId("plugin-license")).ToContainTextAsync("Signed by a trusted publisher");
        await ScreenshotAsync("license-valid");

        await Page.GetByTestId("plugin-license-remove").ClickAsync();
        await ConfirmDialogAsync("Remove license");
        await ExpectSnackbarAsync("The license was removed.");
        await Expect(Page.GetByTestId("plugin-license-state")).ToHaveTextAsync("No license");
        await AssertHealthyAsync();
    }

    /// <summary>
    /// The Licenses section and the license settings keep the card's inner spacing: the empty state, the fields, the note and the Save
    /// button sit inside their card with the section padding on both sides (left to right and right to left, desktop and phone width),
    /// and the empty state does not touch the settings heading. Screenshots with CONTEXTINDEX_E2E_SCREENSHOTS.
    /// </summary>
    [Theory]
    [InlineData("en")]
    [InlineData("ar")]
    public async Task The_licenses_section_and_its_settings_keep_the_card_padding(string culture)
    {
        await GotoAsync($"/culture/set?culture={culture}&returnUrl=%2Fadmin%2Fplugins%2Fsettings");
        var licenses = Page.Locator("[data-ui-id='admin.plugins.licenses']");
        var settings = Page.GetByTestId("plugin-license-settings");
        await Expect(Page.GetByTestId("plugin-licenses-empty")).ToBeVisibleAsync();
        await Expect(Page.GetByTestId("plugin-license-settings-save")).ToBeVisibleAsync();

        var directory = Environment.GetEnvironmentVariable("CONTEXTINDEX_E2E_SCREENSHOTS");
        foreach (var width in new[] { 1200, 390 })
        {
            await Page.SetViewportSizeAsync(width, 1600);
            await licenses.ScrollIntoViewIfNeededAsync();
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
                foreach (var theme in new[] { "light", "dark" })
                {
                    await Page.EvaluateAsync("t => window.ci.theme.set(t)", theme);
                    await Page.WaitForTimeoutAsync(400);
                    var top = (await licenses.BoundingBoxAsync())!;
                    var bottom = (await settings.BoundingBoxAsync())!;
                    var scroll = await Page.EvaluateAsync<float>("() => window.scrollY");
                    await Page.ScreenshotAsync(new PageScreenshotOptions
                    {
                        Path = Path.Combine(directory, $"licenses-{culture}-{width}-{theme}.png"), FullPage = true,
                        Clip = new Clip { X = Math.Max(0, top.X - 8), Y = scroll + top.Y - 8, Width = Math.Min(width, top.Width + 16), Height = bottom.Y + bottom.Height - top.Y + 16 },
                    });
                }
            }

            // Inline insets of each block from the edges of the card that contains it, and the gap between the empty state and the
            // settings heading below it.
            var layout = await Page.EvaluateAsync<LicensesLayout>("""
                () => {
                  const q = s => document.querySelector(s);
                  const box = el => (el.closest('.ci-field') ?? el).getBoundingClientRect();
                  const inset = el => {
                    const card = el.closest('.ci-section').getBoundingClientRect(), r = box(el);
                    return Math.min(r.left - card.left, card.right - r.right);
                  };
                  const blocks = [q('[data-testid=plugin-licenses-empty]'), q("[data-ui-id='admin.plugins.licenses.settings.warning-days']"),
                    q("[data-ui-id='admin.plugins.licenses.settings.email-rule']"), q('[data-testid=plugin-license-settings-hint]') ?? q('[data-testid=plugin-license-settings] p.ci-xs'),
                    q('[data-testid=plugin-license-settings-save]')];
                  const heading = q('[data-testid=plugin-license-settings] :is(h2, h3)');
                  return {
                    insets: blocks.map(inset),
                    gap: heading.getBoundingClientRect().top - q('[data-testid=plugin-licenses-empty]').getBoundingClientRect().bottom,
                    overflow: document.documentElement.scrollWidth - document.documentElement.clientWidth,
                  };
                }
                """);
            Assert.All(layout.Insets, inset => Assert.True(inset >= 12, $"A block of the licenses section is {inset:0.#} px from the card edge at {width} px ({culture})."));
            Assert.True(layout.Gap >= 12, $"The empty state is {layout.Gap:0.#} px from the settings heading at {width} px ({culture}).");
            Assert.True(layout.Overflow <= 0, $"The page scrolls sideways by {layout.Overflow} px at {width} px ({culture}).");
        }
        await GotoAsync("/culture/set?culture=en&returnUrl=%2Fadmin%2Fplugins%2Fsettings");
    }

    private sealed class LicensesLayout
    {
        public double[] Insets { get; set; } = [];
        public double Gap { get; set; }
        public double Overflow { get; set; }
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        try { Directory.Delete(work, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }
}
