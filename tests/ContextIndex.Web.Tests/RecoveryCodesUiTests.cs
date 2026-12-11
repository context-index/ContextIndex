// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Globalization;
using ContextIndex.Web.Components.Shared;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The recovery code set (setup, the codes page after sign-in, the profile): the codes, Copy / Download (.txt) / Print for the
/// document-level handlers of js/ci.js, and the text file with the explanation, in every UI language.
/// </summary>
public sealed class RecoveryCodesUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private static readonly string[] Codes = Enumerable.Range(0, 10).Select(i => $"abcd{(char)('a' + i)}-fgh2{(char)('3' + i % 6)}").ToArray();

    public RecoveryCodesUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    [Fact]
    public void The_set_shows_ten_codes_with_copy_download_and_print_wired_to_the_text_file()
    {
        var cut = context.Render<RecoveryCodeList>(p => p.Add(c => c.Codes, Codes).Add(c => c.UserName, "mira o'neil")
            .Add(c => c.CreatedAt, new DateTimeOffset(2026, 11, 23, 10, 5, 0, TimeSpan.Zero)));
        Assert.Equal(Codes, cut.FindAll("[data-testid=recovery-code]").Select(e => e.TextContent));
        Assert.Equal("ltr", cut.Find("[data-testid=recovery-codes]").GetAttribute("dir"));
        var file = cut.Find("#recovery-codes-file");
        Assert.True(file.HasAttribute("hidden"));
        Assert.Contains("Account: mira o'neil", file.TextContent, StringComparison.Ordinal);
        Assert.Contains("Created: 2026-11-23 10:05 UTC", file.TextContent, StringComparison.Ordinal);
        Assert.Contains("Use a recovery code", file.TextContent, StringComparison.Ordinal);
        Assert.Contains(" 1. " + Codes[0], file.TextContent, StringComparison.Ordinal);
        Assert.Contains("10. " + Codes[9], file.TextContent, StringComparison.Ordinal);
        Assert.Equal("recovery-codes-file", cut.Find("[data-testid=recovery-copy]").GetAttribute("data-ci-recovery-copy"));
        var download = cut.Find("[data-testid=recovery-download]");
        Assert.Equal("recovery-codes-file", download.GetAttribute("data-ci-recovery-download"));
        // The file name keeps only safe characters of the user name.
        Assert.Equal("contextindex-recovery-codes-miraoneil.txt", download.GetAttribute("data-ci-file-name"));
        Assert.Equal("recovery-codes", cut.Find("[data-testid=recovery-print]").GetAttribute("data-ci-recovery-print"));
        Assert.Equal("Download (.txt)", download.TextContent.Trim());
        Assert.Equal("status", cut.Find("[data-ci-recovery-status]").GetAttribute("role"));
    }

    [Theory]
    [InlineData("de", "Herunterladen (.txt)", "Wiederherstellungscode verwenden")]
    [InlineData("ar", "تنزيل (.txt)", "استخدام رمز استرداد")]
    [InlineData("pt", "Transferir (.txt)", "Usar um código de recuperação")]
    public void The_set_is_localized(string language, string download, string help)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        var cut = context.Render<RecoveryCodeList>(p => p.Add(c => c.Codes, Codes).Add(c => c.UserName, "mira"));
        Assert.Equal(download, cut.Find("[data-testid=recovery-download]").TextContent.Trim());
        Assert.Contains(help, cut.Find("#recovery-codes-file").TextContent, StringComparison.Ordinal);
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();
}
