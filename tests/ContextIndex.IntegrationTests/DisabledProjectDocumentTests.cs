// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Projects;
using ContextIndex.Core.Security;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Knowledge;
using ContextIndex.Modules.Knowledge.Documents;
using ContextIndex.Modules.Projects;
using Microsoft.Extensions.DependencyInjection;

namespace ContextIndex.IntegrationTests;

/// <summary>Documents of a disabled project cannot be read, neither by path nor by document id.</summary>
public sealed class DisabledProjectDocumentTests
{
    [Fact]
    public async Task Documents_of_disabled_projects_are_not_readable_by_id()
    {
        await using var env = await TestEnvironment.CreateAsync();
        var docs = env.CopyExamples("legacy-docs");
        await env.CreateProjectAsync("legacy", ("docs", docs, SourceKind.Documentation));
        await env.IndexAsync("legacy");
        var id = await env.WithScopeAsync(async sp => (await sp.GetRequiredService<IKnowledgeIndexReader>().ListDocumentsAsync(
            new DocumentListQuery { ProjectIds = ["legacy"], Limit = 1 }, CancellationToken.None)).First().Id);
        Task<DocumentContent> ReadAsync() => env.WithScopeAsync(sp =>
            sp.GetRequiredService<DocumentService>().GetAsync(TestEnvironment.Admin, id, null, null, null, null, null, false, CancellationToken.None));
        Assert.NotEmpty((await ReadAsync()).Content);

        await env.WithScopeAsync(async sp =>
        {
            var projects = sp.GetRequiredService<ProjectService>();
            var project = (await projects.GetAsync(TestEnvironment.Admin, "legacy"))!;
            project.Enabled = false;
            return await projects.UpdateAsync(TestEnvironment.Admin, project);
        });
        await Assert.ThrowsAsync<NotFoundException>(ReadAsync);
    }
}
