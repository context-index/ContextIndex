// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Globalization;
using ContextIndex.Infrastructure.UsageStatistics;
using ContextIndex.Web.Components.Shared;

namespace ContextIndex.Web.Tests;

/// <summary>
/// "Last sent report" on Administration → Usage statistics: nothing sent yet, the exact payload (indented) with the time and the receiver's
/// answer (accepted, duplicate, rejected, no answer), the history of the last sends with "Show", the stable UI ids, and the right-to-left
/// rendering (Arabic) with the technical values kept left-to-right.
/// </summary>
public sealed class UsageLastSentReportUiTests : IAsyncDisposable
{
    private readonly BunitContext context = TestHost.Create();
    private static readonly DateTimeOffset SentAt = new(2026, 11, 27, 9, 30, 0, TimeSpan.Zero);
    private const string Payload = """{"schema":2,"batchId":"11111111-2222-4333-8444-555555555555","buckets":[{"sequence":1,"counters":{"index.runs{trigger=manual}":1}}]}""";

    public UsageLastSentReportUiTests()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en");
    }

    private static UsageStatisticsStatus Status() => new()
    {
        Enabled = true, EndpointConfigured = true, EndpointHost = "usage.example.org", EndpointSource = "configuration", ChainVerified = true, RetentionDays = 30,
    };

    private static UsageSentReportSummary Summary(long id, string outcome = UsageSentReportOutcomes.Accepted, int status = 200, string? code = null, bool duplicate = false,
        string channel = UsageAuditChannels.Ui) => new()
    {
        Id = id, SentAt = SentAt.AddHours(-id), BatchId = "11111111-2222-4333-8444-555555555555", Schema = 2, Buckets = 3, PayloadBytes = Payload.Length,
        Outcome = outcome, Accepted = outcome == UsageSentReportOutcomes.Accepted, StatusCode = status, Code = code, Duplicate = duplicate, Channel = channel,
    };

    private IRenderedComponent<UsageStatisticsPanel> Render(IReadOnlyList<UsageSentReportSummary>? history, UsageSentReportSummary? shown, Action<long>? select = null) =>
        context.Render<UsageStatisticsPanel>(p => p
            .Add(c => c.Status, Status())
            .Add(c => c.PreviewJson, "{}")
            .Add(c => c.SentReports, history)
            .Add(c => c.SelectedSent, shown is null ? null : new UsageSentReportDetail { Report = shown, Payload = Payload })
            .Add(c => c.SelectSent, (long id) => select?.Invoke(id)));

    [Fact]
    public void Before_the_first_send_the_section_says_so()
    {
        var cut = Render([], null);
        var section = cut.Find("[data-ui-id='admin.usage-statistics.last-sent']");
        Assert.Contains("Last sent report", section.TextContent, StringComparison.Ordinal);
        Assert.Equal("No report has been sent yet.", cut.Find("[data-ui-id='admin.usage-statistics.last-sent.empty']").TextContent.Trim());
        Assert.Empty(cut.FindAll("[data-testid=usage-last-sent-payload]"));
    }

    [Fact]
    public void While_loading_a_skeleton_is_shown()
    {
        var cut = Render(null, null);
        Assert.Empty(cut.FindAll("[data-testid=usage-last-sent-empty]"));
        Assert.NotEmpty(cut.Find("[data-testid=usage-last-sent]").QuerySelectorAll(".ci-skeleton, [class*=skeleton]"));
    }

    [Fact]
    public void The_last_report_shows_the_exact_payload_indented_the_time_and_the_answer()
    {
        var last = Summary(1);
        var cut = Render([last, Summary(2, UsageSentReportOutcomes.Transient, 503, "http-503", channel: UsageAuditChannels.System)], last);

        var response = cut.Find("[data-ui-id='admin.usage-statistics.last-sent.response']");
        Assert.Equal("accepted", response.GetAttribute("data-outcome"));
        Assert.Equal("Accepted", cut.Find("[data-testid=usage-last-sent-outcome]").TextContent.Trim());
        Assert.Equal("HTTP 200", cut.Find("[data-testid=usage-last-sent-status]").TextContent.Trim());
        Assert.Empty(cut.FindAll("[data-testid=usage-last-sent-hint]"));
        Assert.Contains("3 hours, schema 2", cut.Find("[data-testid=usage-last-sent-content]").TextContent, StringComparison.Ordinal);
        Assert.Equal("Send now on this page", cut.Find("[data-testid=usage-last-sent-channel]").TextContent.Trim());
        Assert.Contains("11111111-2222-4333-8444-555555555555", response.TextContent, StringComparison.Ordinal);

        var code = cut.Find("[data-testid=usage-last-sent-payload] code").TextContent;
        Assert.Contains("\n", code, StringComparison.Ordinal);
        Assert.Contains("\"index.runs{trigger=manual}\": 1", code, StringComparison.Ordinal);
        Assert.NotNull(cut.Find("[data-ui-id='admin.usage-statistics.last-sent.payload']"));
        Assert.Contains("compact JSON", cut.Find("[data-testid=usage-last-sent-payload-hint]").TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(UsageSentReportOutcomes.Rejected, 400, "invalid-schema", "Rejected", "HTTP 400 · invalid-schema", "refused these hours for good")]
    [InlineData(UsageSentReportOutcomes.Transient, 0, "network", "Not stored", "No answer (network error or timeout)", "sent again later")]
    [InlineData(UsageSentReportOutcomes.Unauthorized, 401, "invalid-signature", "Signature refused", "HTTP 401 · invalid-signature", "sent again later")]
    public void Refused_and_unanswered_reports_say_what_happens_to_the_hours(string outcome, int status, string code, string label, string statusText, string hint)
    {
        var report = Summary(1, outcome, status, code);
        var cut = Render([report], report);
        Assert.Equal(label, cut.Find("[data-testid=usage-last-sent-outcome]").TextContent.Trim());
        Assert.Equal(statusText, cut.Find("[data-testid=usage-last-sent-status]").TextContent.Trim());
        Assert.Contains(hint, cut.Find("[data-testid=usage-last-sent-hint]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void A_duplicate_is_explained()
    {
        var report = Summary(1, duplicate: true);
        var cut = Render([report], report);
        Assert.Contains("counted once", cut.Find("[data-testid=usage-last-sent-hint]").TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void The_history_lists_the_last_sends_and_shows_another_one()
    {
        long? selected = null;
        var history = new[] { Summary(1), Summary(2, UsageSentReportOutcomes.Rejected, 422, "implausible"), Summary(3) };
        var cut = Render(history, history[0], id => selected = id);
        Assert.Equal(3, cut.FindAll("[data-testid=usage-sent-history-row]").Count);
        Assert.Contains("Last sends (at most 10)", cut.Find("[data-ui-id='admin.usage-statistics.last-sent.history']").TextContent, StringComparison.Ordinal);
        Assert.Single(cut.FindAll("[data-testid=usage-sent-history-shown]"));
        var buttons = cut.FindAll("[data-ui-id='admin.usage-statistics.last-sent.history.show']");
        Assert.Equal(["2", "3"], buttons.Select(b => b.GetAttribute("data-ui-key")).ToArray());
        Assert.StartsWith("Show the report sent at ", buttons[0].GetAttribute("aria-label"), StringComparison.Ordinal);
        buttons[0].Click();
        Assert.Equal(2, selected);
    }

    [Fact]
    public void Right_to_left_keeps_the_technical_values_left_to_right()
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("ar");
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("ar");
        var report = Summary(1, UsageSentReportOutcomes.Rejected, 400, "invalid-schema");
        var cut = Render([report, Summary(2)], report);
        Assert.Contains("آخر تقرير أُرسِل", cut.Find("[data-testid=usage-last-sent]").TextContent, StringComparison.Ordinal);
        Assert.Equal("مرفوض", cut.Find("[data-testid=usage-last-sent-outcome]").TextContent.Trim());
        Assert.Equal("ltr", cut.Find("[data-testid=usage-last-sent-status]").GetAttribute("dir"));
        Assert.Contains("ltr", cut.Find("[data-testid=usage-last-sent-response]").QuerySelector(".ci-mono")!.GetAttribute("dir"), StringComparison.Ordinal);
        Assert.Contains("ساعات", cut.Find("[data-testid=usage-last-sent-content]").TextContent, StringComparison.Ordinal);
        Assert.Contains("عرض", cut.Find("[data-testid=usage-sent-history-show]").TextContent, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("de", "Zuletzt gesendeter Bericht", "Angenommen")]
    [InlineData("fr", "Dernier rapport envoyé", "Accepté")]
    [InlineData("tr", "Son gönderilen rapor", "Kabul edildi")]
    public void The_section_is_localized(string language, string title, string accepted)
    {
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(language);
        var report = Summary(1);
        var cut = Render([report], report);
        Assert.Contains(title, cut.Find("[data-testid=usage-last-sent]").TextContent, StringComparison.Ordinal);
        Assert.Equal(accepted, cut.Find("[data-testid=usage-last-sent-outcome]").TextContent.Trim());
    }

    public async ValueTask DisposeAsync() => await context.DisposeAsync();
}
