// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ContextIndex.Infrastructure.Persistence;
using ContextIndex.Infrastructure.Storage;
using ContextIndex.Modules.Projects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests.Storage;

/// <summary>
/// The HTTP API of project deletion on the real web host: a client that cancels the DELETE midway (the case that orphaned a 5.9 GB
/// project), a repeated DELETE, the deletion status and the storage cleanup endpoints.
/// </summary>
public sealed class ProjectDeletionApiTests(ProjectDeletionApiTests.Fixture fixture) : IClassFixture<ProjectDeletionApiTests.Fixture>
{
    public sealed class Fixture : WebTestFactory
    {
        public DeletionProbe Probe { get; } = new();

        protected override void ConfigureTestServices(IServiceCollection services) => services.AddSingleton<IProjectDeletionParticipant>(Probe);
    }

    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private async Task<HttpClient> AdminAsync()
    {
        await fixture.EnsureAdminAsync();
        return await fixture.LoginAsync("admin", WebTestFactory.AdminPassword);
    }

    private async Task<List<Core.Auditing.AuditEvent>> AuditAsync(string target)
    {
        using var scope = fixture.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().AuditEvents.AsNoTracking().Where(a => a.Target == target).OrderBy(a => a.Id).ToListAsync();
    }

    private static async Task<ProjectDeletionStatus> WaitDoneAsync(HttpClient client, string id)
    {
        for (var i = 0; i < 300; i++)
        {
            var status = (await client.GetFromJsonAsync<ProjectDeletionStatus>($"/api/v1/manage/projects/{id}/deletion", Web))!;
            if (status.State is ProjectDeletionStates.Completed or ProjectDeletionStates.Failed) return status;
            await Task.Delay(100);
        }
        throw new TimeoutException("The deletion did not finish.");
    }

    [Fact]
    public async Task A_client_that_gives_up_midway_does_not_stop_the_deletion_and_one_outcome_is_audited()
    {
        var admin = await AdminAsync();
        await fixture.CreateIndexedProjectAsync("cancelled", new Dictionary<string, string> { ["readme.md"] = "# Cancelled\n\nText.\n" });
        var database = Assert.Single(await DatabasesAsync("cancelled"));
        var file = fixture.Services.GetRequiredService<ProjectDatabaseLocator>().SqliteFile(database);
        var gate = fixture.Probe.Hold("cancelled");

        using var giveUp = new CancellationTokenSource();
        var request = admin.DeleteAsync("/api/v1/manage/projects/cancelled?wait=60", giveUp.Token);
        await fixture.Probe.Reached["cancelled"].Task.WaitAsync(TimeSpan.FromMinutes(1));
        await giveUp.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);

        // While it runs: hidden from the project list and the API, the deletion status says so.
        var listed = await admin.GetFromJsonAsync<JsonElement>("/api/v1/manage/projects");
        Assert.DoesNotContain(listed.EnumerateArray(), p => p.GetProperty("id").GetString() == "cancelled");
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/v1/manage/projects/cancelled")).StatusCode);
        Assert.Equal(ProjectDeletionStates.Running, (await admin.GetFromJsonAsync<ProjectDeletionStatus>("/api/v1/manage/projects/cancelled/deletion", Web))!.State);

        gate.SetResult();
        Assert.Equal(ProjectDeletionStates.Completed, (await WaitDoneAsync(admin, "cancelled")).State);
        Assert.False(File.Exists(file));
        // The deletion journal is marked completed just before the outcome is audited: wait for the audit row.
        var audit = await AuditAsync("cancelled");
        for (var i = 0; i < 100 && !audit.Any(a => a.Action == "project.deleted"); i++)
        {
            await Task.Delay(50);
            audit = await AuditAsync("cancelled");
        }
        var deleted = Assert.Single(audit, a => a.Action == "project.deleted");
        Assert.True(deleted.Success);
        Assert.Equal("admin", deleted.Actor);
        Assert.Equal(Core.Auditing.AuditChannels.Api, deleted.Channel);
        Assert.DoesNotContain(audit, a => a.Details?.Contains("cancelled", StringComparison.Ordinal) == true && a.Action == "project.deleted" && !a.Success);
    }

    [Fact]
    public async Task A_repeated_delete_joins_the_running_one_and_a_delete_after_the_end_answers_404()
    {
        var admin = await AdminAsync();
        await fixture.CreateIndexedProjectAsync("twice", new Dictionary<string, string> { ["readme.md"] = "# Twice\n" });
        var gate = fixture.Probe.Hold("twice");

        var first = await admin.DeleteAsync("/api/v1/manage/projects/twice?wait=0");
        Assert.Equal(HttpStatusCode.Accepted, first.StatusCode);
        Assert.Equal("/api/v1/manage/projects/twice/deletion", first.Headers.Location?.ToString());
        await fixture.Probe.Reached["twice"].Task.WaitAsync(TimeSpan.FromMinutes(1));
        var second = await admin.DeleteAsync("/api/v1/manage/projects/twice?wait=0");
        Assert.Equal(HttpStatusCode.Accepted, second.StatusCode);
        Assert.Equal(ProjectDeletionStates.Running, (await second.Content.ReadFromJsonAsync<ProjectDeletionStatus>(Web))!.State);

        gate.SetResult();
        Assert.Equal(ProjectDeletionStates.Completed, (await WaitDoneAsync(admin, "twice")).State);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.DeleteAsync("/api/v1/manage/projects/twice")).StatusCode);
        Assert.Equal(1, fixture.Probe.Calls["twice"]);
        var audit = await AuditAsync("twice");
        Assert.Single(audit, a => a.Action == "project.deleted" && a.Success);
        Assert.Equal(2, audit.Count(a => a.Action == "project.deletion-requested"));
    }

    [Fact]
    public async Task A_small_project_is_deleted_within_the_request_and_a_failure_answers_409_and_is_retried_by_deleting_again()
    {
        var admin = await AdminAsync();
        await fixture.CreateIndexedProjectAsync("quick", new Dictionary<string, string> { ["readme.md"] = "# Quick\n" });
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync("/api/v1/manage/projects/quick")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync("/api/v1/manage/projects/never-deleted/deletion")).StatusCode);

        await fixture.CreateIndexedProjectAsync("fragile", new Dictionary<string, string> { ["readme.md"] = "# Fragile\n" });
        fixture.Probe.FailuresLeft["fragile"] = 1;
        var failed = await admin.DeleteAsync("/api/v1/manage/projects/fragile");
        Assert.Equal(HttpStatusCode.Conflict, failed.StatusCode);
        var problem = await failed.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("project-deletion-failed", problem.GetProperty("code").GetString());
        Assert.Contains("Simulated failure", problem.GetProperty("detail").GetString(), StringComparison.Ordinal);
        var cleanup = await admin.GetFromJsonAsync<StorageCleanupReport>("/api/v1/admin/storage/orphans", Web);
        Assert.Contains(cleanup!.UnfinishedDeletions, d => d.ProjectId == "fragile" && d.State == ProjectDeletionStates.Failed);
        Assert.Equal(HttpStatusCode.NoContent, (await admin.DeleteAsync("/api/v1/manage/projects/fragile")).StatusCode);
        var audit = await AuditAsync("fragile");
        Assert.Equal([false, true], audit.Where(a => a.Action == "project.deleted").Select(a => a.Success));
    }

    [Fact]
    public async Task The_cleanup_endpoints_list_and_require_the_typed_confirmation()
    {
        var admin = await AdminAsync();
        var report = await admin.GetFromJsonAsync<StorageCleanupReport>("/api/v1/admin/storage/orphans", Web);
        Assert.NotNull(report);
        var refused = await admin.PostAsJsonAsync("/api/v1/admin/storage/orphans/remove", new { all = true, confirmation = "yes" });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        var nothing = await admin.PostAsJsonAsync("/api/v1/admin/storage/orphans/remove", new { keys = new[] { "sqlite:unknown-0123abcd.db" }, confirmation = "REMOVE" });
        Assert.Equal(HttpStatusCode.BadRequest, nothing.StatusCode);
    }

    private async Task<List<ProjectDatabase>> DatabasesAsync(string projectId)
    {
        using var scope = fixture.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ContextIndexDbContext>().ProjectDatabases.AsNoTracking().Where(d => d.ProjectId == projectId).ToListAsync();
    }
}
