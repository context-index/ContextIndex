// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Infrastructure.Plugins.Data;

namespace ContextIndex.IntegrationTests.Plugins;

public sealed class PluginDataETagTests
{
    [Fact]
    public void The_tag_identifies_the_entry_even_when_the_version_and_contents_match()
    {
        var original = new PluginDataRecord { Id = 1, Version = 1, Sha256 = "abcd" };
        var tag = PluginDataService.ETag(original);
        Assert.Equal(tag, PluginDataService.ETag(new PluginDataRecord { Id = 1, Version = 1, Sha256 = "abcd" }));
        Assert.NotEqual(tag, PluginDataService.ETag(new PluginDataRecord { Id = 1, Version = 2, Sha256 = "abcd" }));
        Assert.NotEqual(tag, PluginDataService.ETag(new PluginDataRecord { Id = 2, Version = 1, Sha256 = "abcd" }));
    }
}
