// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using ContextIndex.Media.Catalog;
using ContextIndex.Media.Screenshots;
using static ContextIndex.UnitTests.Media.MediaFixture;

namespace ContextIndex.UnitTests.Media;

/// <summary><c>media regenerate --render-mode</c>: the option, the generator's environment, the registry's renderer and its check.</summary>
public sealed class RenderModeTests
{
    [Fact]
    public void Software_is_the_default_and_only_two_modes_exist()
    {
        Assert.Equal(RenderModes.Software, RenderModes.Parse(null));
        Assert.Equal(RenderModes.Software, RenderModes.Parse("software"));
        Assert.Equal(RenderModes.Gpu, RenderModes.Parse("gpu"));
        Assert.Throws<ArgumentException>(() => RenderModes.Parse("cuda"));
    }

    [Fact]
    public void Software_removes_the_generator_variables_so_the_shell_cannot_turn_on_the_gpu()
    {
        var environment = RenderModes.GeneratorEnvironment(RenderModes.Software, windows: true, linux: false);
        Assert.Equal(3, environment.Count);
        Assert.All(environment.Values, Assert.Null);
    }

    [Theory]
    [InlineData(true, false, "--use-angle=d3d11")]
    [InlineData(false, true, "--use-angle=vulkan")]
    public void Gpu_uses_the_platforms_angle_backend_and_requires_a_gpu(bool windows, bool linux, string angle)
    {
        var environment = RenderModes.GeneratorEnvironment(RenderModes.Gpu, windows, linux);
        var args = environment[RenderModes.BrowserArgsVariable]!.Split(' ');
        Assert.Contains(angle, args);
        Assert.Contains("--enable-gpu-rasterization", args);
        Assert.Contains("--ignore-gpu-blocklist", args);
        Assert.Equal("chromium", environment[RenderModes.BrowserChannelVariable]);
        Assert.Equal("1", environment[RenderModes.RequireGpuVariable]);
    }

    [Fact]
    public void Gpu_is_refused_on_other_platforms() =>
        Assert.Throws<InvalidOperationException>(() => RenderModes.GeneratorEnvironment(RenderModes.Gpu, windows: false, linux: false));

    [Theory]
    [InlineData("ANGLE (NVIDIA, NVIDIA GeForce RTX 4090 Direct3D11 vs_5_0 ps_5_0, D3D11)", "enabled", false)]
    [InlineData("ANGLE (NVIDIA, NVIDIA GeForce RTX 4090 Direct3D11 vs_5_0 ps_5_0, D3D11)", "disabled_software", true)]
    [InlineData("ANGLE (Google, Vulkan 1.3.0 (SwiftShader Device (Subzero)), SwiftShader driver)", "enabled", true)]
    [InlineData("ANGLE (Microsoft, Microsoft Basic Render Driver Direct3D11 vs_5_0 ps_5_0, D3D11)", "enabled", true)]
    [InlineData("llvmpipe (LLVM 17.0.6, 256 bits)", "enabled", true)]
    [InlineData(null, "enabled", true)]
    [InlineData("ANGLE (NVIDIA)", null, true)]
    public void A_gpu_report_without_hardware_drawing_counts_as_software(string? renderer, string? rasterization, bool software) =>
        Assert.Equal(software, RenderModes.IsSoftware(renderer, rasterization));

    [Fact]
    public void Validate_warns_about_a_screenshot_whose_images_mix_renderers_and_the_database_keeps_the_renderer()
    {
        var repo = Repository();
        var registry = Registry(repo);
        Generate(registry, repo);
        List<string> Mixed() => RegistryValidator.Validate(registry, Model(repo, registry), new RegistryBuilder(Config(), "."), null, null, null)
            .Where(f => f.Message.Contains("mix renderers", StringComparison.Ordinal)).Select(f => f.ToString()).ToList();
        Assert.Empty(Mixed());

        var shot = registry.Find("overview/stats")!;
        shot.Variants["en.dark"].Renderer = RenderModes.Gpu;
        var warning = Assert.Single(Mixed());
        Assert.StartsWith("warning: overview/stats", warning);
        Assert.Contains("1 gpu", warning);

        var database = Path.Combine(Path.GetTempPath(), $"media-render-{Guid.NewGuid():N}.sqlite");
        try
        {
            CatalogSync.Build(database, new CatalogSet { Screenshots = registry });
            Assert.Equal(RenderModes.Gpu, CatalogSync.Read(database)!.Screenshots.Find("overview/stats")!.Variants["en.dark"].Renderer);
        }
        finally
        {
            File.Delete(database);
        }

        foreach (var variant in shot.Variants.Values) variant.Renderer = RenderModes.Gpu;
        Assert.Empty(Mixed());
    }
}
