// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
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
    private ILocator CatalogEntry => Page.GetByTestId("model-entry").Filter(new() { HasText = "multilingual-e5-small (int8, 384 dimensions)" }).Last;
    private ILocator ProfileRow(string name) => Page.GetByTestId("profile-table").Locator("tbody tr").Filter(new() { HasText = name });

    [Fact]
    public async Task Providers_are_searchable_and_the_old_project_view_still_opens()
    {
        await GotoAsync("/admin/models?tab=providers");
        var providers = Page.Locator("#providers");
        await Expect(providers.GetByText("Built in", new() { Exact = true })).ToHaveCountAsync(3);
        await providers.GetByRole(AriaRole.Searchbox).FillAsync("ollama");
        await Expect(providers.Locator("li")).ToHaveCountAsync(1);
        await Expect(providers.Locator("li")).ToContainTextAsync("Ollama");
        await GotoAsync("/admin/models?tab=projects");
        await Expect(Page.Locator("[data-ui-id='admin.models.tab.vector-spaces']")).ToHaveAttributeAsync("aria-selected", "true");
        await Expect(Page.Locator("#projects")).ToBeVisibleAsync();
    }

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
        await SelectAsync("Provider", "Ollama · Built in", dialog);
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
        await Expect(row.Locator("[data-testid=profile-test-result][data-ok=false]").Filter(new() { HasText = "is not reachable" })).ToBeVisibleAsync(new() { Timeout = 60_000 });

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
        await Expect(entry.Locator(".ci-status").Filter(new() { HasTextRegex = new Regex("^\\s*Downloading \\d+ %\\s*$") })).ToBeVisibleAsync();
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

    private ILocator Entry(string displayName) => Page.GetByTestId("model-entry").Filter(new() { HasText = displayName }).Last;

    [Fact]
    public async Task Catalog_shows_recommendations_and_requires_accepting_the_Gemma_license()
    {
        await GotoAsync("/admin/models");
        var e5 = CatalogEntry;
        await Expect(e5).ToContainTextAsync("Fastest");
        await Expect(e5.GetByTestId("model-measured")).ToContainTextAsync("Recall@10");
        // The model behind the default profile is marked and offers no redundant "Use this model".
        await Expect(e5.GetByTestId("model-default-badge")).ToHaveTextAsync("Default model");
        await Expect(e5.GetByRole(AriaRole.Button, new() { Name = "Use this model" })).ToHaveCountAsync(0);
        // Two EmbeddingGemma cards: the 4-bit model (measured best quality) and its fp32 GPU variant; both need the Gemma Terms of Use.
        var gemma = Entry("EmbeddingGemma 300M (4-bit");
        await Expect(gemma).ToContainTextAsync("Best quality, also for code");
        await Expect(gemma).ToContainTextAsync("License acceptance required");
        await Expect(gemma.GetByTestId("model-default-badge")).ToHaveCountAsync(0);
        await Expect(gemma.GetByTestId("model-in-use-badge")).ToHaveCountAsync(0);
        await Expect(gemma.GetByRole(AriaRole.Button, new() { Name = "Use this model" })).ToBeVisibleAsync();
        await Expect(gemma.GetByTestId("model-advice")).ToContainTextAsync("Gemma Terms of Use");
        // The GPU variants have their own advice texts, never a raw resource key.
        await Expect(Entry("multilingual-e5-small (fp16")).Not.ToContainTextAsync("ModelAdvice_");
        var gemmaGpu = Entry("EmbeddingGemma 300M (fp32");
        await Expect(gemmaGpu).Not.ToContainTextAsync("ModelAdvice_");
        await Expect(gemmaGpu).Not.ToContainTextAsync("Best quality, also for code");
        await Expect(gemmaGpu).ToContainTextAsync("License acceptance required");
        await Expect(gemmaGpu.GetByTestId("model-advice")).ToContainTextAsync("Gemma Terms of Use");

        // Downloading Gemma opens the license dialog first; the download button stays disabled until the terms are accepted.
        await gemma.GetByRole(AriaRole.Button, new() { Name = "Download" }).ClickAsync();
        var license = Page.GetByTestId("license-dialog");
        await Expect(license).ToBeVisibleAsync();
        await Expect(license.GetByRole(AriaRole.Link, new() { Name = "Read the Gemma Terms of Use" })).ToHaveAttributeAsync("href", "https://ai.google.dev/gemma/terms");
        var accept = license.GetByRole(AriaRole.Button, new() { Name = "Accept and download" });
        await Expect(accept).ToBeDisabledAsync();
        await license.GetByLabel("I have read and accept the Gemma Terms of Use.").CheckAsync();
        await Expect(accept).ToBeEnabledAsync();
        await license.GetByRole(AriaRole.Button, new() { Name = "Cancel" }).ClickAsync();
        await Expect(license).ToBeHiddenAsync();
        await Expect(gemma).ToContainTextAsync("Not installed");

        // The fp32 variant asks for the same acceptance before its download.
        await gemmaGpu.GetByRole(AriaRole.Button, new() { Name = "Download" }).ClickAsync();
        await Expect(license).ToBeVisibleAsync();
        await Expect(license.GetByRole(AriaRole.Button, new() { Name = "Accept and download" })).ToBeDisabledAsync();
        await license.GetByRole(AriaRole.Button, new() { Name = "Cancel" }).ClickAsync();
        await Expect(license).ToBeHiddenAsync();
        await Expect(gemmaGpu).ToContainTextAsync("Not installed");
        await AssertHealthyAsync();
    }

    [Fact]
    public async Task Use_this_model_creates_a_profile_from_the_catalog_preset()
    {
        await GotoAsync("/admin/models");
        var arctic = Entry("Snowflake Arctic Embed L v2.0");
        await arctic.GetByRole(AriaRole.Button, new() { Name = "Use this model" }).ClickAsync();
        var dialog = Page.GetByTestId("use-model-dialog");
        await Expect(dialog).ToBeVisibleAsync();
        await Expect(dialog).ToContainTextAsync("snowflake-arctic-embed-l-v2.0");
        await Expect(dialog).ToContainTextAsync("The model is not installed yet.");
        // As the system default, every project without an own profile would switch (none exist in this test server).
        await dialog.GetByLabel("Make it the system default (all projects without an own profile)").CheckAsync();
        await dialog.GetByLabel("Make it the system default (all projects without an own profile)").UncheckAsync();
        await dialog.GetByRole(AriaRole.Button, new() { Name = "Apply" }).ClickAsync();
        await ExpectSnackbarAsync("Embedding profile saved.");
        var row = ProfileRow("Snowflake Arctic Embed L v2.0 (int8, 1024 dimensions)");
        await Expect(row).ToContainTextAsync("snowflake-arctic-embed-l-v2.0");
        await Expect(row).ToContainTextAsync("1024 dimensions");
        await Expect(row).Not.ToContainTextAsync("Default");

        await row.GetByRole(AriaRole.Button, new() { Name = "Delete Snowflake Arctic Embed L v2.0 (int8, 1024 dimensions)" }).ClickAsync();
        await ConfirmDialogAsync("Delete");
        await Expect(row).ToHaveCountAsync(0);
        await AssertHealthyAsync();
    }
}
