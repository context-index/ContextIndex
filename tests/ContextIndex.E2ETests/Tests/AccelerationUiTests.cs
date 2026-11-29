using System.Text;
using ContextIndex.E2ETests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// Administration → Plugins with the acceleration and free-plugin features: the GPU acceleration section without a pack (the hint and the
/// catalog link, every GPU on built-in), and a free plugin that may become paid, which is installed only after its terms are confirmed.
/// </summary>
public sealed class AccelerationUiTests(PackageServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<PackageServerFixture>(fixture, playwright), IClassFixture<PackageServerFixture>
{
    private readonly string work = Path.Combine(Path.GetTempPath(), "ci-e2e-acc-" + Guid.NewGuid().ToString("N")[..8]);

    [Fact]
    public async Task Without_a_pack_the_acceleration_section_says_how_to_get_one_and_every_GPU_uses_the_built_in_provider()
    {
        await GotoAsync("/admin/ai-models#hardware");
        var section = Page.GetByTestId("plugin-acceleration");
        await Expect(section).ToBeVisibleAsync();
        await Expect(section).ToHaveAttributeAsync("data-ui-id", "admin.ai-models.hardware.acceleration");
        await Expect(section.GetByTestId("plugin-acceleration-none")).ToContainTextAsync("No acceleration pack is selected");
        await Expect(section.Locator("a[href='/admin/plugins/store']")).ToHaveTextAsync("Open the catalog");
        // Whatever GPUs this machine has: without a pack each uses the built-in provider.
        var effective = section.GetByTestId("plugin-acceleration-effective");
        for (var i = 0; i < await effective.CountAsync(); i++) await Expect(effective.Nth(i)).ToContainTextAsync("Built-in");
        await Expect(section.GetByTestId("plugin-acceleration-pack")).ToHaveCountAsync(0);
    }

    [Fact]
    public async Task A_free_plugin_that_may_become_paid_is_installed_only_after_its_terms_are_confirmed()
    {
        Directory.CreateDirectory(work);
        await GotoAsync("/admin/plugins/settings");
        var policy = Page.GetByTestId("plugin-policy-unverified");
        if (!await policy.IsCheckedAsync())
        {
            await policy.CheckAsync();
            await ConfirmDialogAsync("Allow");
            await ExpectSnackbarAsync("The package policy was saved.");
        }
        var manifest = """
            { "schemaVersion": 1, "id": "acme.free", "name": "Acme free analyzer", "version": "1.0.0", "publisher": { "name": "Acme Ltd" }, "license": "MIT",
              "pluginApiVersion": 1, "host": { "minVersion": "0.9.0" }, "capabilities": [ "content-analyzer" ],
              "requirements": { "operatingSystems": [ "windows", "linux", "macos" ] }, "pricing": { "model": "free", "mayBecomePaid": true } }
            """;
        var package = E2EPackages.Pack(work, "acme-free", new Dictionary<string, byte[]>
        {
            ["Acme.Lines.dll"] = E2EPackages.Compile("Acme.Lines", E2EPackages.LinesPlugin("1.0.0").Replace("acme.lines", "acme.free", StringComparison.Ordinal)),
            ["contextindex-plugin.json"] = Encoding.UTF8.GetBytes(manifest),
        });

        AllowConsoleError("Validation failed");
        await GotoAsync("/admin/plugins");
        await Page.GetByTestId("plugin-upload-open").ClickAsync();
        await Page.GetByTestId("plugin-upload-input").SetInputFilesAsync(package);
        var terms = Page.GetByTestId("plugin-upload-free-terms");
        await Expect(terms).ToContainTextAsync("This plugin is free today. It may become paid later; downloading it now does not grant a permanent right to use it if it becomes paid.");
        var install = Page.GetByTestId("plugin-upload-free-terms-install");
        await Expect(install).ToBeDisabledAsync();
        await Page.GetByTestId("plugin-upload-free-terms-accept").CheckAsync();
        await install.ClickAsync();
        await ExpectSnackbarAsync("acme.free 1.0.0 was installed.");
        await Page.Locator("dialog[open]").GetByRole(AriaRole.Button, new() { Name = "Cancel" }).ClickAsync();
        await Expect(Page.Locator("[data-testid=plugin-card]").Filter(new() { HasText = "acme.free" })).ToHaveCountAsync(1);
    }
}
