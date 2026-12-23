// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
using System.Net;
using System.Security.Cryptography;
using System.Text;
using ContextIndex.Core.Versioning;
using ContextIndex.Infrastructure.Updates;
using ContextIndex.Modules.Monitoring.Notifications;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Updates;

/// <summary>A scripted GitHub: answers requests in-process and records them (no network).</summary>
public sealed class FakeGitHub : HttpMessageHandler
{
    public Func<HttpRequestMessage, HttpResponseMessage> Respond { get; set; } = _ => new HttpResponseMessage(HttpStatusCode.NotFound);
    public List<HttpRequestMessage> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        lock (Requests) Requests.Add(request);
        return Task.FromResult(Respond(request));
    }

    public static HttpResponseMessage Json(string json, string? etag = null)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        if (etag is not null) response.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue(etag);
        return response;
    }
}

public sealed class UpdateCheckTests
{
    private const string Repository = "acme/contextindex";

    internal static string ReleasesJson(params (string Tag, bool Prerelease, bool Draft, string Body)[] releases) =>
        "[" + string.Join(",", releases.Select(r => $$"""
            {"tag_name":"{{r.Tag}}","name":"ContextIndex {{r.Tag}}","prerelease":{{(r.Prerelease ? "true" : "false")}},"draft":{{(r.Draft ? "true" : "false")}},
             "published_at":"2026-11-01T10:00:00Z","html_url":"https://github.com/acme/contextindex/releases/tag/{{r.Tag}}","body":{{System.Text.Json.JsonSerializer.Serialize(r.Body)}},
             "assets":[]}
            """)) + "]";

    internal static async Task<(TestEnvironment Env, FakeGitHub GitHub, UpdateService Service)> CreateAsync(string installed = "1.1.0", string channel = "stable",
        IReadOnlyDictionary<string, string?>? settings = null, Action<IServiceCollection>? configure = null)
    {
        var github = new FakeGitHub();
        var values = new Dictionary<string, string?> { ["ContextIndex:Updates:Repository"] = Repository };
        if (settings is not null) foreach (var (k, v) in settings) values[k] = v;
        var env = await TestEnvironment.CreateAsync(settingsOverrides: values, configureServices: s =>
        {
            s.AddHttpClient(GitHubReleaseClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => github);
            configure?.Invoke(s);
        });
        var service = env.Services.GetRequiredService<UpdateService>();
        service.Installed = ProductInfo.Parse(installed + "+0123456789abcdef", channel, null, Repository, null);
        return (env, github, service);
    }

    [Fact]
    public async Task A_new_installation_checks_periodically_by_default_and_reading_the_status_requests_nothing()
    {
        var (env, github, service) = await CreateAsync();
        await using var _ = env;
        var status = await service.GetStatusAsync(CancellationToken.None);
        Assert.True(status.Settings.Enabled);
        Assert.Equal(UpdateChannels.Stable, status.Settings.Channel);
        Assert.True(status.Settings.Notify);
        // The first periodic check is due at once (the background service runs it after the start); reading the status is local.
        Assert.Equal(DateTimeOffset.MinValue, status.NextCheckAt);
        Assert.Null(status.LastCheck);
        Assert.False(status.UpdateAvailable);
        Assert.Empty(github.Requests);

        // Turned off: no periodic check at all.
        var off = await service.SaveSettingsAsync(status.Settings with { Enabled = false }, "admin", null, CancellationToken.None);
        Assert.Null(off.NextCheckAt);
        Assert.Empty(github.Requests);
    }

    [Fact]
    public async Task Turning_off_update_notifications_from_the_notification_resolves_it_keeps_the_check_and_is_audited()
    {
        var (env, github, service) = await CreateAsync();
        await using var _ = env;
        github.Respond = _ => FakeGitHub.Json(ReleasesJson(("v1.2.0", false, false, "## Fixed\n\n- things")));
        var available = await service.CheckNowAsync("admin", null, CancellationToken.None);
        Assert.True(available.UpdateAvailable);
        var center = env.Services.GetRequiredService<NotificationCenter>();
        Assert.Equal(UpdateService.NotificationKind, Assert.Single(center.Transient).Kind);

        var off = await service.TurnOffNotificationsAsync("alice", "u-1", CancellationToken.None);

        Assert.False(off.Settings.Notify);
        Assert.True(off.Settings.Enabled);
        Assert.Equal(UpdateChannels.Stable, off.Settings.Channel);
        Assert.True(off.UpdateAvailable);
        Assert.Empty(center.Transient);
        Assert.False((await service.GetSettingsAsync(CancellationToken.None)).Notify);
        // A later check finds the release again but notifies nobody.
        await service.CheckNowAsync("system", null, CancellationToken.None);
        Assert.Empty(center.Transient);

        // Audited old → new, once: a second "turn off" changes nothing and writes nothing.
        await service.TurnOffNotificationsAsync("alice", "u-1", CancellationToken.None);
        var audit = await env.WithScopeAsync(sp => Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
            sp.GetRequiredService<ContextIndex.Infrastructure.Persistence.ContextIndexDbContext>().AuditEvents));
        var change = Assert.Single(audit, a => a.Action == "updates.settings-changed");
        Assert.Equal("alice", change.Actor);
        Assert.Equal("u-1", change.ActorId);
        Assert.Equal("Notify: true → false", change.Details);

        // Administration → Updates turns them on again: the notification is back.
        var on = await service.SaveSettingsAsync(off.Settings with { Notify = true }, "alice", "u-1", CancellationToken.None);
        Assert.True(on.Settings.Notify);
        Assert.Single(center.Transient);
    }

    [Fact]
    public async Task A_check_finds_the_latest_release_of_the_channel_and_sends_no_installation_data()
    {
        var (env, github, service) = await CreateAsync();
        await using var _ = env;
        github.Respond = _ => FakeGitHub.Json(ReleasesJson(
            ("v1.2.0", false, false, "## Fixed\n\n- things"), ("v1.3.0-rc.1", true, false, "rc"), ("v9.9.9", false, true, "draft"),
            ("nightly", false, false, "not semver"), ("v1.1.0", false, false, "installed"), ("v1.0.0", false, false, "old")));

        var status = await service.CheckNowAsync("admin", null, CancellationToken.None);

        var request = Assert.Single(github.Requests);
        Assert.Equal("https://api.github.com/repos/acme/contextindex/releases?per_page=30", request.RequestUri!.ToString());
        Assert.Equal("ContextIndex-UpdateCheck/1", request.Headers.UserAgent.ToString());
        Assert.Null(request.Headers.Authorization);
        Assert.Null(request.Content);
        Assert.True(status.LastCheck!.Success);
        Assert.Equal("1.2.0", status.Latest!.Version);
        Assert.True(status.UpdateAvailable);
        Assert.Equal(["1.2.0"], status.Newer.Select(r => r.Version));
        Assert.DoesNotContain(status.LastCheck.Releases, r => r.Version == "9.9.9");
        Assert.Contains(UpdateWarnings.SkippedReleases, status.Warnings);
        Assert.Equal(UpdateService.NotificationKind, env.Services.GetRequiredService<NotificationCenter>().Transient.Single().Kind);

        // The prerelease channel also offers release candidates.
        var pre = await service.SaveSettingsAsync(status.Settings with { Channel = UpdateChannels.Prerelease }, "admin", null, CancellationToken.None);
        Assert.Equal("1.3.0-rc.1", pre.Latest!.Version);
        Assert.Equal(["1.3.0-rc.1", "1.2.0"], pre.Newer.Select(r => r.Version));
        // Notifications off: the transient notification disappears.
        await service.SaveSettingsAsync(pre.Settings with { Notify = false }, "admin", null, CancellationToken.None);
        Assert.Empty(env.Services.GetRequiredService<NotificationCenter>().Transient);
    }

    [Fact]
    public async Task Prerelease_and_development_installations_compare_by_semver_precedence()
    {
        var json = ReleasesJson(("v1.2.0", false, false, ""), ("v1.2.0-rc.2", true, false, ""));
        var installed = ProductInfo.Parse("1.2.0-rc.2+abcdef1", "prerelease", null, null, null);
        var state = new UpdateCheckState { Success = true, Releases = GitHubReleaseClient.Parse(Encoding.UTF8.GetBytes(json), ["github.com"]).Releases };
        var rc = UpdateService.Evaluate(installed, new UpdateSettings(), state, true, Repository, DeploymentKind.Direct);
        Assert.True(rc.UpdateAvailable);
        Assert.Equal("1.2.0", rc.Latest!.Version);

        var dev = UpdateService.Evaluate(ProductInfo.Parse("1.2.0-dev+abcdef1", "dev", null, null, null), new UpdateSettings(), state, true, Repository, DeploymentKind.Direct);
        Assert.True(dev.UpdateAvailable);
        Assert.Contains(UpdateWarnings.DevelopmentBuild, dev.Warnings);

        var current = UpdateService.Evaluate(ProductInfo.Parse("1.2.0+abcdef1", "stable", null, null, null), new UpdateSettings(), state, true, Repository, DeploymentKind.Direct);
        Assert.False(current.UpdateAvailable);
        Assert.Empty(current.Warnings);

        var withdrawn = UpdateService.Evaluate(ProductInfo.Parse("1.1.5+abcdef1", "stable", null, null, null), new UpdateSettings(), state, true, Repository, DeploymentKind.Direct);
        Assert.Contains(UpdateWarnings.InstalledNotPublished, withdrawn.Warnings);

        var major = UpdateService.Evaluate(ProductInfo.Parse("0.9.0+abcdef1", "stable", null, null, null), new UpdateSettings(), state, true, Repository, DeploymentKind.Direct);
        Assert.Contains(UpdateWarnings.MajorUpgrade, major.Warnings);
    }

    /// <summary>
    /// The first release is the prerelease 0.9.0-beta.1 (docs/VERSIONING.md, "Version plan"). A beta installation is offered the later betas
    /// on both channels (the stored channel of new and upgraded installations is "stable"), and the final release once it is published:
    /// from then on the stable channel offers final releases only.
    /// </summary>
    [Fact]
    public void A_beta_installation_is_offered_later_betas_on_both_channels_and_the_final_release_once_it_exists()
    {
        var installed = ProductInfo.Parse("0.9.0-beta.1+abcdef1", "prerelease", null, null, null);
        var betas = Releases(("v0.9.0-beta.2", true, ""), ("v0.9.0-beta.1", true, ""));
        foreach (var channel in new[] { UpdateChannels.Stable, UpdateChannels.Prerelease })
        {
            var status = UpdateService.Evaluate(installed, new UpdateSettings { Channel = channel }, betas, true, Repository, DeploymentKind.Direct);
            Assert.True(status.UpdateAvailable, channel);
            Assert.Equal("0.9.0-beta.2", status.Latest!.Version);
            Assert.Equal(["0.9.0-beta.2"], status.Newer.Select(r => r.Version));
            Assert.DoesNotContain(UpdateWarnings.InstalledNotPublished, status.Warnings);
        }

        var final = Releases(("v0.9.1-beta.1", true, ""), ("v0.9.0", false, ""), ("v0.9.0-beta.1", true, ""));
        var stable = UpdateService.Evaluate(installed, new UpdateSettings { Channel = UpdateChannels.Stable }, final, true, Repository, DeploymentKind.Direct);
        Assert.True(stable.UpdateAvailable);
        Assert.Equal("0.9.0", stable.Latest!.Version);
        Assert.Equal(["0.9.0"], stable.Newer.Select(r => r.Version));
        Assert.DoesNotContain(UpdateWarnings.MajorUpgrade, stable.Warnings);
        var prerelease = UpdateService.Evaluate(installed, new UpdateSettings { Channel = UpdateChannels.Prerelease }, final, true, Repository, DeploymentKind.Direct);
        Assert.Equal("0.9.1-beta.1", prerelease.Latest!.Version);
        Assert.Equal(["0.9.1-beta.1", "0.9.0"], prerelease.Newer.Select(r => r.Version));
    }

    [Fact]
    public void A_final_installation_gets_final_releases_on_the_stable_channel_and_prereleases_only_on_the_prerelease_channel()
    {
        var installed = ProductInfo.Parse("1.0.0+abcdef1", "stable", null, null, null);
        var state = Releases(("v1.1.0-rc.1", true, ""), ("v1.0.1", false, ""), ("v1.0.0", false, ""));
        var stable = UpdateService.Evaluate(installed, new UpdateSettings(), state, true, Repository, DeploymentKind.Direct);
        Assert.Equal("1.0.1", stable.Latest!.Version);
        Assert.Equal(["1.0.1"], stable.Newer.Select(r => r.Version));
        var prerelease = UpdateService.Evaluate(installed, new UpdateSettings { Channel = UpdateChannels.Prerelease }, state, true, Repository, DeploymentKind.Direct);
        Assert.Equal("1.1.0-rc.1", prerelease.Latest!.Version);
        Assert.Equal(["1.1.0-rc.1", "1.0.1"], prerelease.Newer.Select(r => r.Version));

        // Only a newer prerelease: a final installation on the stable channel stays up to date.
        var onlyBeta = Releases(("v1.1.0-beta.1", true, ""), ("v1.0.0", false, ""));
        var upToDate = UpdateService.Evaluate(installed, new UpdateSettings(), onlyBeta, true, Repository, DeploymentKind.Direct);
        Assert.False(upToDate.UpdateAvailable);
        Assert.Equal("1.0.0", upToDate.Latest!.Version);
        Assert.Empty(upToDate.Newer);
        Assert.False(UpdateService.OffersPrereleases(installed, new UpdateSettings(), onlyBeta.Releases));
    }

    [Fact]
    public void An_installation_newer_than_every_release_is_up_to_date_on_both_channels()
    {
        var beta = ProductInfo.Parse("0.9.0-beta.8+abcdef1", "prerelease", null, null, null);
        var final = ProductInfo.Parse("1.0.0+abcdef1", "stable", null, null, null);
        var state = Releases(("v0.9.0", false, ""), ("v0.9.0-beta.7", true, ""), ("v0.9.0-beta.6", true, ""));
        var betas = Releases(("v0.9.0-beta.7", true, ""), ("v0.9.0-beta.6", true, ""));
        foreach (var channel in new[] { UpdateChannels.Stable, UpdateChannels.Prerelease })
        {
            var settings = new UpdateSettings { Channel = channel };
            var newestBeta = UpdateService.Evaluate(beta, settings, betas, true, Repository, DeploymentKind.Direct);
            Assert.False(newestBeta.UpdateAvailable, channel);
            Assert.Empty(newestBeta.Newer);
            Assert.Equal("0.9.0-beta.7", newestBeta.Latest!.Version);
            Assert.Contains(UpdateWarnings.InstalledNotPublished, newestBeta.Warnings);
            var newestFinal = UpdateService.Evaluate(final, settings, state, true, Repository, DeploymentKind.Direct);
            Assert.False(newestFinal.UpdateAvailable, channel);
            Assert.Empty(newestFinal.Newer);
        }
    }

    /// <summary>
    /// The notification path of the owner report: an upgraded installation (settings written by the migration UpdateCheckDefaultOn:
    /// periodic check off, channel "stable", notifications on) running 0.9.0-beta.6 checks and is told about 0.9.0-beta.7, as a warning
    /// when its notes have a Security section, in-app and on the notification channels.
    /// </summary>
    [Fact]
    public async Task A_beta_installation_with_the_stored_stable_channel_is_notified_of_a_newer_beta_with_security_fixes_as_a_warning()
    {
        var publisher = new Chat.CapturingPublisher();
        var (env, github, service) = await CreateAsync(installed: "0.9.0-beta.6", channel: "prerelease",
            configure: s => s.AddSingleton<ContextIndex.Core.Notifications.INotificationPublisher>(publisher));
        await using var _ = env;
        await service.SaveSettingsAsync(new UpdateSettings { Enabled = false, Channel = UpdateChannels.Stable, Notify = true }, "upgrade", null, CancellationToken.None);
        github.Respond = _ => FakeGitHub.Json(ReleasesJson(
            ("v0.9.0-beta.7", true, false, "### Security\n\n- Fixed a path traversal."), ("v0.9.0-beta.6", true, false, "### Added\n\n- things")));

        var status = await service.CheckNowAsync("admin", null, CancellationToken.None);

        Assert.Equal(UpdateChannels.Stable, status.Settings.Channel);
        Assert.True(status.UpdateAvailable);
        Assert.True(status.SecurityUpdate);
        Assert.Equal("0.9.0-beta.7", status.Latest!.Version);
        var item = env.Services.GetRequiredService<NotificationCenter>().Transient.Single();
        Assert.Equal(UpdateService.SecurityNotificationKind, item.Kind);
        Assert.Equal("warning", item.Severity);
        var sent = Assert.Single(await publisher.WaitForAsync(ContextIndex.Core.Notifications.NotificationEventTypes.UpdateAvailable));
        Assert.Equal(ContextIndex.Core.Notifications.NotificationSeverity.Warning, sent.Severity);
        Assert.Equal("Security update: ContextIndex 0.9.0-beta.7 is available", sent.Title);
    }

    private static UpdateCheckState Releases(params (string Tag, bool Prerelease, string Body)[] releases) => new()
    {
        Success = true,
        Releases = GitHubReleaseClient.Parse(Encoding.UTF8.GetBytes(ReleasesJson(releases.Select(r => (r.Tag, r.Prerelease, false, r.Body)).ToArray())), ["github.com"]).Releases,
    };

    /// <summary>
    /// Owner report 2026-12-21: an installed 0.9.0-beta.6 with the default (stable) channel said "up to date" although 0.9.0-beta.7 was
    /// published. Every release so far is a prerelease, so the stable channel had no candidate at all.
    /// </summary>
    [Fact]
    public void A_prerelease_installation_on_the_stable_channel_is_offered_a_newer_prerelease()
    {
        var installed = ProductInfo.Parse("0.9.0-beta.6+abcdef1", "prerelease", null, null, null);
        var state = Releases(("v0.9.0-beta.7", true, ""), ("v0.9.0-beta.6", true, ""), ("v0.9.0-beta.5", true, ""));

        var status = UpdateService.Evaluate(installed, new UpdateSettings(), state, true, Repository, DeploymentKind.Direct);

        Assert.Equal(UpdateChannels.Stable, status.Settings.Channel);
        Assert.True(status.UpdateAvailable);
        Assert.Equal("0.9.0-beta.7", status.Latest!.Version);
        Assert.Equal(["0.9.0-beta.7"], status.Newer.Select(r => r.Version));
        Assert.DoesNotContain(UpdateWarnings.InstalledNotPublished, status.Warnings);
    }

    /// <summary>The release workflow copies the CHANGELOG section into the GitHub release, so "### Security" marks a security release.</summary>
    [Theory]
    [InlineData("### Highlights\n\n- New\n\n### Security\n\n- Fixed a path traversal.\n", true)]
    [InlineData("## Security\r\n\r\nPlain text counts as content.\r\n", true)]
    [InlineData("### security ###\n- lower case and closing hashes\n", true)]
    [InlineData("## Security\n\n### Details\n\n- A subsection belongs to the security section.\n", true)]
    [InlineData("### Security\n\n### Fixed\n\n- An empty security section, then another section.\n", false)]
    [InlineData("### Fixed\n\n- Security of the sign-in page was improved.\n", false)]
    [InlineData("### Security fixes\n\n- Not the Keep a Changelog heading.\n", false)]
    [InlineData("```\n### Security\n- inside a code block\n```\n", false)]
    [InlineData("#Security\n- not a heading without a space\n", false)]
    [InlineData("", false)]
    public void A_security_section_in_the_notes_marks_a_security_release(string notes, bool security) =>
        Assert.Equal(security, ReleaseNotesText.HasSecuritySection(notes));

    [Fact]
    public async Task A_newer_release_with_a_security_section_is_announced_as_a_warning()
    {
        var publisher = new Chat.CapturingPublisher();
        var (env, github, service) = await CreateAsync(configure: s => s.AddSingleton<ContextIndex.Core.Notifications.INotificationPublisher>(publisher));
        await using var _ = env;
        // The security fix is in 1.2.0, the latest release 1.3.0 has none: an installation on 1.1.0 still needs the fix.
        github.Respond = _ => FakeGitHub.Json(ReleasesJson(
            ("v1.3.0", false, false, "### Added\n\n- feature"), ("v1.2.0", false, false, "### Security\n\n- Fixed a path traversal."),
            ("v1.1.0", false, false, "### Security\n\n- An older fix that is installed already.")));

        var status = await service.CheckNowAsync("admin", null, CancellationToken.None);

        Assert.True(status.SecurityUpdate);
        Assert.Equal("1.3.0", status.Latest!.Version);
        Assert.Equal([false, true], status.Newer.Select(r => r.Security));
        var item = env.Services.GetRequiredService<NotificationCenter>().Transient.Single();
        Assert.Equal(UpdateService.SecurityNotificationKind, item.Kind);
        Assert.Equal("warning", item.Severity);
        Assert.Contains("security fixes", item.Message, StringComparison.Ordinal);
        var sent = Assert.Single(await publisher.WaitForAsync(ContextIndex.Core.Notifications.NotificationEventTypes.UpdateAvailable));
        Assert.Equal(ContextIndex.Core.Notifications.NotificationSeverity.Warning, sent.Severity);
        Assert.Equal("Security update: ContextIndex 1.3.0 is available", sent.Title);
        Assert.Equal("1.3.0", sent.Arguments![0]);

        // With 1.2.0 installed, the remaining update has no security section: an ordinary, informational update.
        service.Installed = ProductInfo.Parse("1.2.0+0123456789abcdef", "stable", null, Repository, null);
        var later = await service.GetStatusAsync(CancellationToken.None);
        Assert.True(later.UpdateAvailable);
        Assert.False(later.SecurityUpdate);
        item = env.Services.GetRequiredService<NotificationCenter>().Transient.Single();
        Assert.Equal(UpdateService.NotificationKind, item.Kind);
        Assert.Equal("info", item.Severity);
    }

    [Fact]
    public async Task The_notification_channels_get_an_information_for_an_ordinary_update()
    {
        var publisher = new Chat.CapturingPublisher();
        await new ContextIndex.Infrastructure.Notifications.UpdateNotifications(publisher).PublishAsync("1.3.0", "1.2.0", security: false, CancellationToken.None);
        var sent = Assert.Single(publisher.Events);
        Assert.Equal(ContextIndex.Core.Notifications.NotificationSeverity.Info, sent.Severity);
        Assert.Equal("ContextIndex 1.3.0 is available", sent.Title);
        Assert.Equal("update.available|1.3.0", sent.DedupKey);
    }

    [Fact]
    public async Task Conditional_requests_reuse_the_cached_releases()
    {
        var (env, github, service) = await CreateAsync();
        await using var _ = env;
        github.Respond = _ => FakeGitHub.Json(ReleasesJson(("v1.2.0", false, false, "")), "\"abc\"");
        await service.CheckNowAsync("admin", null, CancellationToken.None);
        github.Respond = request =>
        {
            Assert.Equal("\"abc\"", request.Headers.IfNoneMatch.Single().ToString());
            return new HttpResponseMessage(HttpStatusCode.NotModified);
        };
        var status = await service.CheckNowAsync("admin", null, CancellationToken.None);
        Assert.Equal(2, github.Requests.Count);
        Assert.True(status.LastCheck!.Success);
        Assert.Equal("1.2.0", status.Latest!.Version);
    }

    [Fact]
    public async Task Rate_limits_are_honoured_without_further_requests()
    {
        var (env, github, service) = await CreateAsync();
        await using var _ = env;
        github.Respond = _ =>
        {
            var response = new HttpResponseMessage(HttpStatusCode.Forbidden);
            response.Headers.Add("X-RateLimit-Remaining", "0");
            response.Headers.Add("X-RateLimit-Reset", DateTimeOffset.UtcNow.AddMinutes(30).ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture));
            return response;
        };
        var status = await service.CheckNowAsync("admin", null, CancellationToken.None);
        Assert.Equal(UpdateErrors.RateLimited, status.LastCheck!.Error);
        Assert.InRange(status.LastCheck.RetryAfter!.Value, DateTimeOffset.UtcNow.AddMinutes(20), DateTimeOffset.UtcNow.AddMinutes(40));
        await service.CheckNowAsync("admin", null, CancellationToken.None);
        Assert.Single(github.Requests);
    }

    [Fact]
    public async Task Offline_and_failing_servers_are_reported_and_keep_the_last_known_releases()
    {
        var (env, github, service) = await CreateAsync();
        await using var _ = env;
        github.Respond = _ => FakeGitHub.Json(ReleasesJson(("v1.2.0", false, false, "")));
        await service.CheckNowAsync("admin", null, CancellationToken.None);

        github.Respond = _ => throw new HttpRequestException("network down");
        var offline = await service.CheckNowAsync("admin", null, CancellationToken.None);
        Assert.Equal(UpdateErrors.Offline, offline.LastCheck!.Error);
        Assert.Equal(3, github.Requests.Count); // one retry
        Assert.Equal("1.2.0", offline.Latest!.Version);
        Assert.NotNull(offline.LastCheck.RetryAfter);

        foreach (var (status, error) in new[] { (HttpStatusCode.NotFound, UpdateErrors.NotFound), (HttpStatusCode.MovedPermanently, UpdateErrors.Moved),
                                                (HttpStatusCode.BadGateway, UpdateErrors.HttpError) })
        {
            github.Respond = _ =>
            {
                var response = new HttpResponseMessage(status);
                if (status == HttpStatusCode.MovedPermanently) response.Headers.Location = new Uri("https://evil.example/");
                return response;
            };
            Assert.Equal(error, (await service.CheckNowAsync("admin", null, CancellationToken.None)).LastCheck!.Error);
        }
        // Redirects are never followed.
        Assert.DoesNotContain(github.Requests, r => r.RequestUri!.Host == "evil.example");
    }

    [Theory]
    [InlineData("{\"message\":\"not a list\"}")]
    [InlineData("<html>")]
    [InlineData("")]
    public async Task Malformed_responses_are_rejected(string body)
    {
        var (env, github, service) = await CreateAsync();
        await using var _ = env;
        github.Respond = _ => FakeGitHub.Json(body);
        Assert.Equal(UpdateErrors.InvalidResponse, (await service.CheckNowAsync("admin", null, CancellationToken.None)).LastCheck!.Error);
    }

    [Fact]
    public async Task Oversized_responses_are_cut_off()
    {
        var (env, github, service) = await CreateAsync();
        await using var _ = env;
        github.Respond = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(new byte[GitHubReleaseClient.MaxResponseBytes + 1]) };
        Assert.Equal(UpdateErrors.InvalidResponse, (await service.CheckNowAsync("admin", null, CancellationToken.None)).LastCheck!.Error);
    }

    [Fact]
    public void Release_metadata_is_validated_and_sanitized()
    {
        var json = """
            [{"tag_name":"v2.0.0","name":"Evil\u0007 <b>name</b>","prerelease":false,"draft":false,"html_url":"javascript:alert(1)",
              "body":"text\u0000 more","published_at":"not a date",
              "assets":[
                {"name":"contextindex-2.0.0-linux-x64.tar.gz","size":10,"browser_download_url":"https://github.com/acme/contextindex/releases/download/v2.0.0/contextindex-2.0.0-linux-x64.tar.gz","digest":"sha256:AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"},
                {"name":"plain-http.zip","size":10,"browser_download_url":"http://github.com/x.zip"},
                {"name":"other-host.zip","size":10,"browser_download_url":"https://evil.example/x.zip"},
                {"name":"../escape.zip","size":10,"browser_download_url":"https://github.com/x.zip"},
                {"name":"negative.zip","size":-1,"browser_download_url":"https://github.com/x.zip"}]},
             {"tag_name":"v2.0.0+build","name":"build metadata","prerelease":false,"draft":false},
             {"tag_name":"v3.0.0-beta.1","prerelease":false,"draft":false}]
            """;
        var (releases, skipped, valid) = GitHubReleaseClient.Parse(Encoding.UTF8.GetBytes(json), ["github.com"]);
        Assert.True(valid);
        Assert.Equal(1, skipped);
        var beta = releases[0];
        Assert.Equal("3.0.0-beta.1", beta.Version);
        Assert.True(beta.Prerelease); // SemVer prerelease even though the flag says otherwise
        var release = releases[1];
        Assert.Equal("Evil <b>name</b>", release.Name); // control characters removed; HTML is escaped by the UI
        Assert.Null(release.HtmlUrl);
        Assert.Null(release.PublishedAt);
        Assert.Equal("text more", release.Notes);
        var asset = Assert.Single(release.Assets);
        Assert.Equal(new string('a', 64), asset.Sha256);
    }

    [Fact]
    public async Task Settings_are_validated_audited_and_can_be_locked_by_configuration()
    {
        var (env, _, service) = await CreateAsync();
        await using (env)
        {
            await Assert.ThrowsAsync<ArgumentException>(() => service.SaveSettingsAsync(new UpdateSettings { IntervalHours = 1 }, "admin", null, CancellationToken.None));
            await Assert.ThrowsAsync<ArgumentException>(() => service.SaveSettingsAsync(new UpdateSettings { Channel = "nightly" }, "admin", null, CancellationToken.None));
            var saved = await service.SaveSettingsAsync(new UpdateSettings { Enabled = true, IntervalHours = 12 }, "admin", null, CancellationToken.None);
            Assert.True(saved.Settings.Enabled);
            Assert.NotNull(saved.NextCheckAt);
            var audit = await env.WithScopeAsync(sp => Microsoft.EntityFrameworkCore.EntityFrameworkQueryableExtensions.ToListAsync(
                sp.GetRequiredService<ContextIndex.Infrastructure.Persistence.ContextIndexDbContext>().AuditEvents));
            Assert.Contains(audit, a => a.Action == "updates.settings-changed" && a.Details!.Contains("IntervalHours", StringComparison.Ordinal));
        }

        var (locked, github, lockedService) = await CreateAsync(settings: new Dictionary<string, string?> { ["ContextIndex:Updates:Allowed"] = "false" });
        await using (locked)
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => lockedService.CheckNowAsync("admin", null, CancellationToken.None));
            // The default "on" has no effect while the configuration forbids checks; the other settings can still be saved, turning the
            // check off works, turning it on again is refused.
            var lockedStatus = await lockedService.GetStatusAsync(CancellationToken.None);
            Assert.False(lockedStatus.AllowedByConfiguration);
            Assert.Null(lockedStatus.NextCheckAt);
            await lockedService.SaveSettingsAsync(new UpdateSettings { IntervalHours = 48 }, "admin", null, CancellationToken.None);
            await lockedService.SaveSettingsAsync(new UpdateSettings { Enabled = false }, "admin", null, CancellationToken.None);
            await Assert.ThrowsAsync<InvalidOperationException>(() => lockedService.SaveSettingsAsync(new UpdateSettings { Enabled = true }, "admin", null, CancellationToken.None));
            Assert.False((await lockedService.GetStatusAsync(CancellationToken.None)).Settings.Enabled);
            Assert.Empty(github.Requests);
        }
    }

    [Theory]
    [InlineData("8.8.8.8", true)]
    [InlineData("140.82.112.3", true)]
    [InlineData("2606:4700::1111", true)]
    [InlineData("127.0.0.1", false)]
    [InlineData("10.1.2.3", false)]
    [InlineData("172.16.0.1", false)]
    [InlineData("192.168.1.1", false)]
    [InlineData("169.254.169.254", false)]
    [InlineData("100.64.0.1", false)]
    [InlineData("0.0.0.0", false)]
    [InlineData("224.0.0.1", false)]
    [InlineData("::1", false)]
    [InlineData("fe80::1", false)]
    [InlineData("fd00::1", false)]
    [InlineData("::ffff:10.0.0.1", false)]
    [InlineData("2001:db8::1", false)]
    [InlineData("2002:a00:1::1", false)]
    [InlineData("2001:0:4136:e378::1", false)]
    [InlineData("192.88.99.1", false)]
    [InlineData("168.63.129.16", false)]
    [InlineData("::ffff:168.63.129.16", false)]
    [InlineData("100.100.100.200", false)]
    [InlineData("fd00:ec2::254", false)]
    [InlineData("2001:2::1", false)]
    [InlineData("2001:20::1", false)]
    [InlineData("3fff::1", false)]
    [InlineData("64:ff9b::a00:1", false)]
    [InlineData("4000::1", false)]
    [InlineData("2001:4860:4860::8888", true)]
    public void Only_public_addresses_are_connected_to(string address, bool allowed) =>
        Assert.Equal(allowed, OutboundHttp.IsPublic(IPAddress.Parse(address)));

    [Fact]
    public async Task The_real_handler_refuses_to_connect_to_loopback()
    {
        using var client = new HttpClient(OutboundHttp.CreateHandler());
        var error = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync("https://127.0.0.1:9/", TestContext.Current.CancellationToken));
        Assert.Contains("public address", error.Message, StringComparison.Ordinal);
        error = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetAsync("https://localhost:9/", TestContext.Current.CancellationToken));
        Assert.Contains("public address", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("https://github.com/a", true)]
    [InlineData("https://GITHUB.com/a", true)]
    [InlineData("http://github.com/a", false)]
    [InlineData("https://github.com.evil.example/a", false)]
    [InlineData("https://user:pw@github.com/a", false)]
    [InlineData("file:///etc/passwd", false)]
    [InlineData("not a url", false)]
    public void Download_urls_must_be_https_on_allowed_hosts(string url, bool allowed) =>
        Assert.Equal(allowed, OutboundHttp.IsAllowedHttpsUrl(url, ["github.com"], out _));

    internal static string Sha256Hex(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}
