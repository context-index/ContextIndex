using System.Text.RegularExpressions;
using ContextIndex.E2ETests.Infrastructure;
using static Microsoft.Playwright.Assertions;

namespace ContextIndex.E2ETests.Tests;

/// <summary>
/// A server with the real default (ONNX) embedding profile. When <c>CONTEXTINDEX_TEST_MODEL_DIR</c> points to a folder
/// with the catalog model's files (model.onnx, tokenizer.json), a local throttled mirror serves them and the server's
/// <c>ContextIndex:Models:DownloadBaseUrl</c> points to it, so the download → verify → use flow runs without internet.
/// </summary>
public sealed class ModelServerFixture : ServerFixture
{
    public static string? ModelDirectory
    {
        get
        {
            var directory = Environment.GetEnvironmentVariable("CONTEXTINDEX_TEST_MODEL_DIR");
            return !string.IsNullOrWhiteSpace(directory) && File.Exists(Path.Combine(directory, "model.onnx")) ? directory : null;
        }
    }

    public ModelMirror? Mirror { get; private set; }

    protected override AppServerOptions Options => new()
    {
        HashEmbeddings = false,
        Settings = new Dictionary<string, string?>
        {
            // Never contact the internet from tests: without a local model folder the mirror URL is unreachable.
            ["ContextIndex:Models:DownloadBaseUrl"] = Mirror?.BaseUrl ?? "http://127.0.0.1:9",
        },
    };

    public override async ValueTask InitializeAsync()
    {
        if (ModelDirectory is { } directory) Mirror = await ModelMirror.StartAsync(directory, bytesPerSecond: 30L * 1024 * 1024);
        await base.InitializeAsync();
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        if (Mirror is not null) await Mirror.DisposeAsync();
    }
}

/// <summary>Administration → Embedding models: catalog, download from a mirror with progress, verification and profiles.</summary>
public sealed class ModelTests(ModelServerFixture fixture, PlaywrightFixture playwright)
    : BrowserTest<ModelServerFixture>(fixture, playwright), IClassFixture<ModelServerFixture>
{
    private ILocator CatalogEntry => Page.Locator(".mud-paper").Filter(new() { HasText = "multilingual-e5-small (int8, 384 dimensions)" }).Last;
    private ILocator ProfileRow(string name) => Page.Locator(".mud-table tbody tr").Filter(new() { HasText = name });

    [Fact]
    public async Task Embedding_profiles_can_be_created_tested_edited_and_deleted()
    {
        await GotoAsync("/admin/models");
        await Expect(CatalogEntry).ToContainTextAsync("Multilingual retrieval model");
        await Expect(ProfileRow("Local multilingual (default)")).ToContainTextAsync("Default");
        await Expect(ProfileRow("Local multilingual (default)").GetByRole(AriaRole.Button, new() { Name = "Delete Local multilingual (default)" })).ToBeDisabledAsync();

        // Create (with an invalid id first).
        await Page.GetByRole(AriaRole.Button, new() { Name = "New profile" }).ClickAsync();
        var dialog = Dialog;
        await dialog.GetByLabel("Profile id").FillAsync("bad id!");
        await dialog.GetByLabel("Display name").FillAsync("Local Ollama");
        await SelectAsync("Provider", "Ollama (local server)", dialog);
        // The catalog model select is replaced by a free-text model field for non-ONNX providers.
        await Expect(dialog.GetByRole(AriaRole.Combobox, new() { Name = "Model" })).ToHaveCountAsync(0);
        await dialog.GetByLabel("Model", new() { Exact = true }).FillAsync("bge-m3");
        await dialog.GetByLabel("Endpoint", new() { Exact = true }).FillAsync("http://127.0.0.1:9");
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();
        await ExpectSnackbarAsync("The profile id may only contain letters, digits, '-', '_' and '.'.");
        await dialog.GetByLabel("Profile id").FillAsync("ollama-local");
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();
        await ExpectSnackbarAsync("Embedding profile saved.");
        await Expect(Dialog).ToHaveCountAsync(0);
        var row = ProfileRow("Local Ollama");
        await Expect(row).ToContainTextAsync("ollama");
        await Expect(row).ToContainTextAsync("http://127.0.0.1:9");

        // Test: the endpoint is not reachable, which is reported on the row.
        await row.GetByRole(AriaRole.Button, new() { Name = "Test Local Ollama" }).ClickAsync();
        // The error caption (the red Delete icon button carries the same colour class, so match the message element).
        await Expect(row.Locator(".mud-typography.mud-error-text").Filter(new() { HasText = "is not reachable" })).ToBeVisibleAsync(new() { Timeout = 60_000 });

        // Edit.
        await row.GetByRole(AriaRole.Button, new() { Name = "Edit Local Ollama" }).ClickAsync();
        await Expect(Dialog.GetByLabel("Profile id")).ToHaveAttributeAsync("readonly", "");
        await Dialog.GetByLabel("Display name").FillAsync("Ollama (edited)");
        await Dialog.GetByLabel("Model", new() { Exact = true }).FillAsync("nomic-embed-text");
        await Dialog.GetByLabel("Model", new() { Exact = true }).PressAsync("Tab");
        await Expect(Dialog.GetByText(new Regex("ollama:bge-m3.*ollama:nomic-embed-text"))).ToBeVisibleAsync();
        await Dialog.GetByRole(AriaRole.Button, new() { Name = "Save" }).ClickAsync();
        await ExpectSnackbarAsync("Embedding profile saved.");
        await Expect(ProfileRow("Ollama (edited)")).ToContainTextAsync("nomic-embed-text");

        // Delete (with confirmation).
        await ProfileRow("Ollama (edited)").GetByRole(AriaRole.Button, new() { Name = "Delete Ollama (edited)" }).ClickAsync();
        await ConfirmDialogAsync("Delete");
        await ExpectSnackbarAsync("Profile \"Ollama (edited)\" deleted.");
        await Expect(ProfileRow("Ollama (edited)")).ToHaveCountAsync(0);
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Catalog_model_downloads_from_the_mirror_with_progress_verifies_and_embeds()
    {
        Assert.SkipWhen(ModelServerFixture.ModelDirectory is null,
            "Set CONTEXTINDEX_TEST_MODEL_DIR to a folder with the multilingual-e5-small files (model.onnx, tokenizer.json) to run the download test offline.");
        await GotoAsync("/admin/models");
        var entry = CatalogEntry;
        await Expect(entry).ToContainTextAsync("Not installed");
        await Expect(entry).ToContainTextAsync(Server.DataDirectory);

        await entry.GetByRole(AriaRole.Button, new() { Name = "Download" }).ClickAsync();
        await ExpectSnackbarAsync("Download of multilingual-e5-small (int8, 384 dimensions) started.");
        // Live progress (polled every second while the download runs).
        await Expect(entry.GetByRole(AriaRole.Progressbar, new() { Name = "Download progress" })).ToBeVisibleAsync();
        await Expect(entry.Locator(".mud-chip").Filter(new() { HasTextRegex = new Regex("^Downloading \\d+ %$") })).ToBeVisibleAsync();
        await Expect(entry).ToContainTextAsync("Installed", new() { Timeout = 120_000 });
        await ExpectSnackbarAsync("Model download finished.");
        Assert.True(Fixture.Mirror!.Requests >= 2);

        // Verify checksums.
        await entry.GetByRole(AriaRole.Button, new() { Name = "Verify" }).ClickAsync();
        await Expect(entry).ToContainTextAsync("All model files are present and verified.", new() { Timeout = 60_000 });

        // The default profile now produces real 384-dimensional embeddings.
        var row = ProfileRow("Local multilingual (default)");
        await row.GetByRole(AriaRole.Button, new() { Name = "Test Local multilingual (default)" }).ClickAsync();
        await Expect(row).ToContainTextAsync("sample embedding with 384 dimensions", new() { Timeout = 120_000 });

        // Re-download asks first.
        await entry.GetByRole(AriaRole.Button, new() { Name = "Download again" }).ClickAsync();
        await ConfirmDialogAsync("Cancel");
        await AssertHealthyAsync();
    }
}
