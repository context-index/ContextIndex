using System.Globalization;
using ContextIndex.Infrastructure.UsageStatistics;
using ContextIndex.Web.Components.Shared;

namespace ContextIndex.Web.Tests;

/// <summary>
/// The usage statistics UI: the setup option (pre-selected, explained, with the preview link) and the administration panel (switch,
/// receiver states, "Send now" disabled without a receiver with the reason, the real preview JSON with a copy button, delete).
/// </summary>
public sealed class UsageStatisticsUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();

    public UsageStatisticsUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    private static UsageStatisticsStatus Status(bool enabled = true, string source = "configuration", bool configured = true) => new()
    {
        Enabled = enabled, EndpointConfigured = configured, EndpointHost = configured ? "usage.example.org" : null, EndpointSource = source,
        PendingBuckets = 5, SentBuckets = 24, ChainVerified = true, RetentionDays = 30, LastResult = "sent", LastBatchBuckets = 24,
        LastAttemptAt = new DateTimeOffset(2026, 11, 22, 8, 0, 0, TimeSpan.Zero), InstallationId = "00000000-0000-4000-8000-000000000001",
    };

    [Fact]
    public void The_setup_option_is_preselected_explained_and_links_the_preview()
    {
        var cut = context.Render<UsageStatisticsSetupOption>();
        var option = cut.Find("[data-testid=setup-usage-statistics-option]");
        Assert.True(option.HasAttribute("checked"));
        Assert.Equal("usageStatistics", option.GetAttribute("name"));
        Assert.Equal("true", option.GetAttribute("value"));
        Assert.Equal("/account/setup/usage-statistics", cut.Find("[data-testid=setup-usage-preview-link]").GetAttribute("href"));
        Assert.Equal("_blank", cut.Find("[data-testid=setup-usage-preview-link]").GetAttribute("target"));
        var never = cut.Find("[data-testid=usage-statistics-never]").TextContent;
        foreach (var promise in new[] { "No personal data", "no file contents", "no project or file names", "no paths", "no search queries or prompts", "no user names", "IP addresses are not stored" })
            Assert.Contains(promise, never, StringComparison.Ordinal);
        Assert.Contains("only for statistics and to improve the product", cut.Markup, StringComparison.Ordinal);
        Assert.Contains("A client whose source code is public cannot be made fully tamper-proof", cut.Find("[data-testid=usage-statistics-honesty]").TextContent,
            StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("de", "Anonyme Nutzungsstatistik teilen", "Keine personenbezogenen Daten")]
    [InlineData("ar", "مشاركة إحصاءات استخدام مجهولة الهوية", "لا بيانات شخصية")]
    [InlineData("el", "Κοινοποίηση ανώνυμων στατιστικών χρήσης", "Κανένα προσωπικό δεδομένο")]
    public void The_setup_option_is_localized(string language, string option, string never)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        var cut = context.Render<UsageStatisticsSetupOption>();
        Assert.Contains(option, cut.Markup, StringComparison.Ordinal);
        Assert.Contains(never, cut.Find("[data-testid=usage-statistics-never]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_panel_switches_shows_the_real_preview_and_sends_and_deletes()
    {
        bool? switched = null;
        var sent = 0;
        var deleted = 0;
        const string json = "{\n  \"schema\": 1,\n  \"buckets\": []\n}";
        var cut = context.Render<UsageStatisticsPanel>(p => p
            .Add(c => c.Status, Status())
            .Add(c => c.PreviewJson, json)
            .Add(c => c.EnabledChanged, (bool value) => switched = value)
            .Add(c => c.SendNow, () => sent++)
            .Add(c => c.DeleteData, () => deleted++));

        Assert.Equal("usage.example.org", cut.Find("[data-testid=usage-receiver]").TextContent.Trim());
        Assert.Equal("5", cut.Find("[data-testid=usage-pending]").TextContent.Trim());
        Assert.Contains("Sent (24 hours)", cut.Find("[data-testid=usage-last-result]").TextContent, StringComparison.Ordinal);
        Assert.Equal("true", cut.Find("[data-testid=usage-chain]").GetAttribute("data-verified"));
        // The preview is the JSON exactly, read-only, with a copy button.
        var preview = cut.Find("[data-testid=usage-preview]");
        Assert.Equal(json, preview.QuerySelector("code")!.TextContent);
        Assert.NotNull(preview.QuerySelector("button"));
        Assert.Empty(preview.QuerySelectorAll("textarea, input"));

        await cut.InvokeAsync(() => cut.Find("[data-testid=usage-send-now]").Click());
        Assert.Equal(1, sent);
        await cut.InvokeAsync(() => cut.Find("[data-testid=usage-delete]").Click());
        Assert.Equal(1, deleted);
        await cut.InvokeAsync(() => cut.Find("[data-testid=usage-enabled]").Change(false));
        Assert.False(switched);
    }

    [Theory]
    [InlineData("off", "ContextIndex:UsageStatistics:Endpoint is empty")]
    [InlineData("development-build", "Development build")]
    [InlineData("placeholder", "no receiver yet")]
    [InlineData("invalid", "not an HTTPS address")]
    public void Without_a_receiver_send_now_is_disabled_with_the_reason(string source, string reason)
    {
        var cut = context.Render<UsageStatisticsPanel>(p => p.Add(c => c.Status, Status(source: source, configured: false)).Add(c => c.PreviewJson, "{}"));
        Assert.Contains(reason, cut.Find("[data-testid=usage-receiver]").TextContent, StringComparison.Ordinal);
        Assert.True(cut.Find("[data-testid=usage-send-now]").HasAttribute("disabled"));
        Assert.Contains("needs a receiver", cut.Find("[data-testid=usage-send-now-hint]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void Disabled_statistics_say_so_and_cannot_be_sent()
    {
        var cut = context.Render<UsageStatisticsPanel>(p => p.Add(c => c.Status, Status(enabled: false) with { ChainVerified = false, ChainBrokenAtSequence = 7 }));
        Assert.Contains("nothing is collected or sent", cut.Find("[data-testid=usage-disabled-note]").TextContent, StringComparison.Ordinal);
        Assert.True(cut.Find("[data-testid=usage-send-now]").HasAttribute("disabled"));
        Assert.Contains("Turn usage statistics on", cut.Find("[data-testid=usage-send-now-hint]").TextContent, StringComparison.Ordinal);
        Assert.Contains("Broken at hour no. 7", cut.Find("[data-testid=usage-chain]").TextContent, StringComparison.Ordinal);
        Assert.False(cut.Find("[data-testid=usage-enabled]").HasAttribute("checked"));
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();
}
