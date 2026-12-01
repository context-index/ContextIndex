// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using ContextIndex.Infrastructure.Embeddings;

namespace ContextIndex.Web.Tests;

/// <summary>Texts that state facts of the code (download sizes, GPU support) agree with the code in every language.</summary>
public sealed partial class OutdatedTextTests
{
    private static readonly string[] Codes = ["en", "ar", "de", "el", "es", "fr", "it", "pt", "tr"];

    private static Dictionary<string, string> Resources(string code) =>
        XDocument.Load(Path.Combine(TestHost.RepositoryRoot(), "src", "ContextIndex.Web", "Resources",
                code == "en" ? "SharedResource.resx" : $"SharedResource.{code}.resx"))
            .Root!.Elements("data")
            .ToDictionary(e => (string)e.Attribute("name")!, e => (string?)e.Element("value") ?? "", StringComparer.Ordinal);

    /// <summary>The size a description states ("about 135 MB", "2.4 GB", "135 Mo") in bytes, or null.</summary>
    private static double? StatedBytes(string text)
    {
        var match = SizePattern().Match(text);
        if (!match.Success) return null;
        var number = double.Parse(match.Groups[1].Value.Replace(',', '.'), CultureInfo.InvariantCulture);
        return number * (match.Groups[2].Value.StartsWith('G') ? 1e9 : 1e6);
    }

    [Fact]
    public void Embedding_model_descriptions_state_the_download_size_of_the_catalog_files()
    {
        foreach (var model in ModelCatalog.Models)
        {
            Assert.True(StatedBytes(model.Description) is { } stated && Math.Abs(stated - model.TotalBytes) <= model.TotalBytes * 0.05,
                $"{model.Id}: '{model.Description}' vs {model.TotalBytes:N0} bytes");
            var key = "ModelDescription_" + model.Id.Replace('-', '_');
            foreach (var code in Codes)
            {
                var resources = Resources(code);
                if (!resources.TryGetValue(key, out var text)) continue;
                Assert.True(StatedBytes(text) is { } translated && Math.Abs(translated - model.TotalBytes) <= model.TotalBytes * 0.05,
                    $"{code}: {key} = '{text}' vs {model.TotalBytes:N0} bytes");
            }
        }
    }

    [Fact]
    public void No_text_claims_metal_or_cpu_only_local_models()
    {
        // Local chat models run on a Vulkan GPU when one is usable (win-x64, linux-x64), else on the CPU; there is no Metal backend.
        foreach (var code in Codes)
        {
            var resources = Resources(code);
            Assert.DoesNotContain(resources, r => r.Value.Contains("Metal", StringComparison.Ordinal));
        }
        var catalogHint = Resources("en")["AiCatalogHint"];
        Assert.DoesNotContain("All run on the CPU", catalogHint, StringComparison.Ordinal);
        Assert.Contains("GPU", catalogHint, StringComparison.Ordinal);
        // The text each language shows (a pending translation shows the English one).
        foreach (var code in Codes) Assert.Contains("GPU", Resources(code).GetValueOrDefault("AiCatalogHint", catalogHint), StringComparison.Ordinal);
    }

    [GeneratedRegex(@"(\d+(?:[.,]\d+)?)\s*(MB|GB|Mo|Go|ميغابايت|غيغابايت)")]
    private static partial Regex SizePattern();
}
