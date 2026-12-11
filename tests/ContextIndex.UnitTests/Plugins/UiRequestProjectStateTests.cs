// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Plugins;

namespace ContextIndex.UnitTests.Plugins;

public sealed class UiRequestProjectStateTests
{
    [Fact]
    public async Task A_request_without_a_host_reader_returns_no_projects()
    {
        var request = new UiRequest("page", "admin", true, "en", false, null,
            new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>>());

        Assert.Empty(await request.GetProjectsAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task A_request_forwards_the_callers_cancellation_token_to_the_host_reader()
    {
        var request = new UiRequest("page", "reader", false, "en", false, null,
            new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyList<string>>>())
        {
            ReadProjects = cancellationToken => Task.FromCanceled<IReadOnlyList<UiProjectState>>(cancellationToken),
        };
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        var cancelled = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request.GetProjectsAsync(cancellation.Token));
        Assert.Equal(cancellation.Token, cancelled.CancellationToken);
    }
}
