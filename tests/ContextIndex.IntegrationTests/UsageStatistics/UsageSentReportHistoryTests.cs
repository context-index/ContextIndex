// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.UsageStatistics;
using ContextIndex.IntegrationTests.Chat;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.UsageStatistics;

/// <summary>
/// "Last sent report": every report actually transmitted is kept locally with its exact body, the time and the receiver's answer (accepted,
/// rejected, refused signature, no answer), at most <see cref="UsageStatisticsService.SentReportHistory"/>, newest first; the history is deleted
/// with the local statistics; nothing of it is ever sent.
/// </summary>
public sealed class UsageSentReportHistoryTests
{
    private static readonly DateTimeOffset Hour10 = new(2026, 11, 20, 10, 0, 0, TimeSpan.Zero);

    private static List<byte[]> ReportBodies(FakeUsageReceiver receiver) => receiver.Requests.Where(r => r.Path == "/v1/report").Select(r => r.Body).ToList();

    [Theory]
    [InlineData(TestDatabase.Sqlite)]
    [InlineData(TestDatabase.PostgreSql)]
    public async Task The_last_sent_report_is_the_exact_body_the_receiver_got_with_time_and_answer(TestDatabase database)
    {
        var (env, service, receiver, clock) = await UsageStatisticsServiceTests.CreateAsync(database);
        await using var _ = env;
        Assert.Empty(await service.ListSentReportsAsync(CancellationToken.None));
        Assert.Null(await service.GetSentReportAsync(null, CancellationToken.None));

        await UsageStatisticsServiceTests.SeedHourAsync(env, Hour10.AddMinutes(20));
        clock.Set(Hour10.AddHours(3).AddMinutes(10));
        var sentAt = clock.GetUtcNow();
        await service.SendAsync(manual: true, "admin", null, CancellationToken.None);

        var summary = Assert.Single(await service.ListSentReportsAsync(CancellationToken.None));
        var last = await service.GetSentReportAsync(null, CancellationToken.None);
        Assert.NotNull(last);
        Assert.Equal(summary, last.Report);
        var body = Assert.Single(ReportBodies(receiver));
        Assert.Equal(Encoding.UTF8.GetString(body), last.Payload);
        Assert.Equal(body.Length, summary.PayloadBytes);
        Assert.Equal(sentAt, summary.SentAt);
        Assert.Equal(UsageSentReportOutcomes.Accepted, summary.Outcome);
        Assert.True(summary.Accepted);
        Assert.Equal(200, summary.StatusCode);
        Assert.Null(summary.Code);
        Assert.False(summary.Duplicate);
        Assert.Equal(3, summary.Buckets);
        Assert.Equal(UsageReport.CurrentSchema, summary.Schema);
        Assert.Equal(UsageAuditChannels.Ui, summary.Channel);
        using var payload = JsonDocument.Parse(last.Payload);
        Assert.Equal(summary.BatchId, payload.RootElement.GetProperty("batchId").GetString());

        // The indented view is the same JSON; by id gives the same report; an unknown id gives none.
        using (var pretty = JsonDocument.Parse(last.PrettyPayload()))
            Assert.Equal(JsonSerializer.Serialize(payload.RootElement), JsonSerializer.Serialize(pretty.RootElement));
        Assert.Contains('\n', last.PrettyPayload());
        var byId = await service.GetSentReportAsync(summary.Id, CancellationToken.None);
        Assert.Equal(last.Report, byId?.Report);
        Assert.Equal(last.Payload, byId?.Payload);
        Assert.Null(await service.GetSentReportAsync(summary.Id + 1000, CancellationToken.None));

        // Nothing of the history goes into a report.
        clock.Advance(TimeSpan.FromHours(2));
        Assert.DoesNotContain("payloadBytes", await service.PreviewJsonAsync(CancellationToken.None), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Rejections_refused_signatures_and_missing_answers_are_recorded_with_their_status()
    {
        var (env, service, receiver, clock) = await UsageStatisticsServiceTests.CreateAsync();
        await using var _ = env;
        clock.Set(Hour10.AddHours(2).AddMinutes(10));
        receiver.ReportFailures.Enqueue(HttpStatusCode.ServiceUnavailable);
        await service.SendAsync(manual: false, "system", null, CancellationToken.None);
        receiver.ReportFailures.Enqueue(HttpStatusCode.Unauthorized);
        await service.SendAsync(manual: false, "system", null, "reconnect: cloud", CancellationToken.None);
        clock.Advance(TimeSpan.FromHours(1));
        receiver.ReportFailures.Enqueue(HttpStatusCode.UnprocessableEntity);
        await service.SendAsync(manual: true, "admin", null, UsageAuditChannels.Api, CancellationToken.None);

        // Newest first: the rejected batch is final, so the same send went on with the later hours (accepted).
        var history = await service.ListSentReportsAsync(CancellationToken.None);
        Assert.Equal(
            [
                (UsageSentReportOutcomes.Rejected, 422, "test-failure", UsageAuditChannels.Api),
                (UsageSentReportOutcomes.Unauthorized, 401, "test-failure", UsageAuditChannels.Reconnect),
                (UsageSentReportOutcomes.Transient, 503, "test-failure", UsageAuditChannels.System),
            ],
            history.TakeLast(3).Select(h => (h.Outcome, h.StatusCode, h.Code, h.Channel)).ToList());
        Assert.All(history.SkipLast(3), h => Assert.Equal((UsageSentReportOutcomes.Accepted, true, 200, UsageAuditChannels.Api), (h.Outcome, h.Accepted, h.StatusCode, h.Channel)));
        Assert.NotEmpty(history.SkipLast(3));
        Assert.Single(history.TakeLast(3).Select(h => h.BatchId).Distinct());
        // Every recorded payload is a body that reached the receiver (same order, newest first).
        var bodies = ReportBodies(receiver);
        Assert.Equal(bodies.Count, history.Count);
        for (var i = 0; i < history.Count; i++)
            Assert.Equal(Encoding.UTF8.GetString(bodies[^(i + 1)]), (await service.GetSentReportAsync(history[i].Id, CancellationToken.None))!.Payload);
    }

    [Fact]
    public async Task A_network_error_is_recorded_as_no_answer()
    {
        var receiver = new FakeUsageReceiver();
        var failing = new FailingReportHandler(receiver);
        var env = await TestEnvironment.CreateAsync(
            settingsOverrides: new Dictionary<string, string?> { ["ContextIndex:UsageStatistics:Endpoint"] = FakeUsageReceiver.Endpoint },
            configureServices: s => s.AddHttpClient(UsageReceiverClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => failing));
        await using var _ = env;
        var service = env.Services.GetRequiredService<UsageStatisticsService>();
        var clock = new ManualTimeProvider(Hour10.AddHours(2).AddMinutes(10));
        service.Clock = clock;
        await service.SetEnabledAsync(true, "test", null, CancellationToken.None);
        clock.Advance(TimeSpan.FromHours(2));
        await service.SendAsync(manual: true, "admin", null, CancellationToken.None);
        var entry = Assert.Single(await service.ListSentReportsAsync(CancellationToken.None));
        Assert.Equal(UsageSentReportOutcomes.Transient, entry.Outcome);
        Assert.Equal(0, entry.StatusCode);
        Assert.Equal("network", entry.Code);
    }

    [Fact]
    public async Task The_fallback_to_schema_1_records_both_sends()
    {
        var (env, service, receiver, clock) = await UsageStatisticsServiceTests.CreateAsync();
        await using var _ = env;
        receiver.SchemaOneOnly = true;
        clock.Set(Hour10.AddHours(2).AddMinutes(10));
        await service.SendAsync(manual: true, "admin", null, CancellationToken.None);
        var history = await service.ListSentReportsAsync(CancellationToken.None);
        Assert.Equal(2, history.Count);
        Assert.Equal((UsageSentReportOutcomes.Accepted, UsageReport.BasicSchema, 200), (history[0].Outcome, history[0].Schema, history[0].StatusCode));
        Assert.Equal((UsageSentReportOutcomes.Rejected, UsageReport.CurrentSchema, 400, "invalid-schema"),
            (history[1].Outcome, history[1].Schema, history[1].StatusCode, history[1].Code));
        Assert.Equal(history[0].BatchId, history[1].BatchId);
    }

    [Fact]
    public async Task Only_the_last_ten_sends_are_kept_and_deleting_the_local_statistics_deletes_them()
    {
        var (env, service, receiver, clock) = await UsageStatisticsServiceTests.CreateAsync();
        await using var _ = env;
        clock.Set(Hour10.AddHours(2).AddMinutes(10));
        for (var i = 0; i < UsageStatisticsService.SentReportHistory + 2; i++)
        {
            receiver.ReportFailures.Enqueue(HttpStatusCode.InternalServerError);
            await service.SendAsync(manual: true, "admin", null, CancellationToken.None);
            clock.Advance(TimeSpan.FromMinutes(1));
        }
        await service.SendAsync(manual: true, "admin", null, CancellationToken.None);

        var history = await service.ListSentReportsAsync(CancellationToken.None);
        Assert.Equal(UsageStatisticsService.SentReportHistory, history.Count);
        Assert.Equal(UsageStatisticsService.SentReportHistory + 3, ReportBodies(receiver).Count);
        Assert.Equal(UsageSentReportOutcomes.Accepted, history[0].Outcome);
        Assert.Equal(history.OrderByDescending(h => h.SentAt).Select(h => h.Id), history.Select(h => h.Id));
        var stored = await env.WithScopeAsync(async sp => await sp.GetRequiredService<ContextIndexDbContext>().UsageSentReports.CountAsync());
        Assert.Equal(UsageStatisticsService.SentReportHistory, stored);

        await service.DeleteLocalDataAsync("admin", null, CancellationToken.None);
        Assert.Empty(await service.ListSentReportsAsync(CancellationToken.None));
        var details = await env.WithScopeAsync(async sp => await sp.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking()
            .Where(a => a.Action == "usage-statistics.deleted").Select(a => a.Details).SingleAsync());
        Assert.Contains($"sent reports deleted: {UsageStatisticsService.SentReportHistory}", details, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("ui", "ui")]
    [InlineData("api", "api")]
    [InlineData("setup", "setup")]
    [InlineData("system", "system")]
    [InlineData("reconnect: licence renewal", "reconnect")]
    [InlineData("something-else", "system")]
    public void The_channel_is_stored_without_details(string channel, string stored) =>
        Assert.Equal(stored, UsageStatisticsService.SentChannel(channel));

    [Fact]
    public void An_unparsable_payload_is_shown_as_it_was_sent()
    {
        var detail = new UsageSentReportDetail
        {
            Report = new UsageSentReportSummary { BatchId = "b", Outcome = UsageSentReportOutcomes.Accepted, Channel = "ui" },
            Payload = "{not json",
        };
        Assert.Equal("{not json", detail.PrettyPayload());
    }

    /// <summary>Registration works; every report request fails with a network error.</summary>
    private sealed class FailingReportHandler(FakeUsageReceiver inner) : DelegatingHandler(inner)
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            request.RequestUri!.AbsolutePath == "/v1/report" ? throw new HttpRequestException("connection refused") : base.SendAsync(request, cancellationToken);
    }
}

/// <summary>The history over the administration API (browser session of an administrator) and its 404 problem before the first send.</summary>
public sealed class UsageSentReportApiTests(UsageStatisticsWebTests.Fixture fixture) : IClassFixture<UsageStatisticsWebTests.Fixture>
{
    [Fact]
    public async Task The_api_lists_the_sent_reports_and_returns_the_exact_payload()
    {
        var ct = TestContext.Current.CancellationToken;
        var service = fixture.Services.GetRequiredService<UsageStatisticsService>();
        var clock = new ManualTimeProvider(DateTimeOffset.UtcNow);
        service.Clock = clock;
        await service.SetEnabledAsync(true, "test", null, ct);
        await service.DeleteLocalDataAsync("test", null, ct);
        using var admin = await fixture.LoginAsync("admin", WebTestFactory.AdminPassword);
        var anonymous = fixture.CreateClient(new() { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.GetAsync("/api/v1/admin/usage-statistics/sent", ct)).StatusCode);

        Assert.Empty(await admin.GetFromJsonAsync<JsonElement[]>("/api/v1/admin/usage-statistics/sent", ct) ?? []);
        var none = await admin.GetAsync("/api/v1/admin/usage-statistics/sent/last", ct);
        Assert.Equal(HttpStatusCode.NotFound, none.StatusCode);
        Assert.Equal("application/problem+json", none.Content.Headers.ContentType?.MediaType);
        Assert.Equal("usage-statistics-not-sent", (await none.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("code").GetString());

        clock.Advance(TimeSpan.FromHours(2));
        var before = fixture.Receiver.Requests.Count(r => r.Path == "/v1/report");
        Assert.Equal(HttpStatusCode.OK, (await admin.PostAsync("/api/v1/admin/usage-statistics/send", null, ct)).StatusCode);
        var body = fixture.Receiver.Requests.Where(r => r.Path == "/v1/report").Skip(before).Last().Body;

        var list = await admin.GetFromJsonAsync<JsonElement[]>("/api/v1/admin/usage-statistics/sent", ct);
        var first = Assert.Single(list!);
        Assert.Equal("accepted", first.GetProperty("outcome").GetString());
        Assert.Equal(200, first.GetProperty("statusCode").GetInt32());
        Assert.Equal("api", first.GetProperty("channel").GetString());
        Assert.False(first.TryGetProperty("payload", out var _));
        var last = await admin.GetFromJsonAsync<JsonElement>("/api/v1/admin/usage-statistics/sent/last", ct);
        Assert.Equal(Encoding.UTF8.GetString(body), last.GetProperty("payload").GetString());
        Assert.Equal(first.GetProperty("id").GetInt64(), last.GetProperty("report").GetProperty("id").GetInt64());
        var byId = await admin.GetFromJsonAsync<JsonElement>($"/api/v1/admin/usage-statistics/sent/{first.GetProperty("id").GetInt64()}", ct);
        Assert.Equal(last.GetProperty("payload").GetString(), byId.GetProperty("payload").GetString());
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/v1/admin/usage-statistics/sent/999999", ct)).StatusCode);
    }
}
