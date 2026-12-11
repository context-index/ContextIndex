// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Storage;
using ContextIndex.Modules.Knowledge.Graph;
using ContextIndex.Modules.Knowledge.Search;

namespace ContextIndex.IntegrationTests.Relevance;

/// <summary>File roles from path conventions and the ranking of found entities built on them (no repository-specific paths).</summary>
public sealed class SourceFileRoleTests
{
    private const string Public = "{\"accessibility\":\"public\"}";

    [Theory]
    [InlineData("src/libraries/System.Collections/src/System/Collections/Generic/List.cs", SourceFileRole.Implementation)]
    [InlineData("src/Orders/OrderService.cs", SourceFileRole.Implementation)]
    [InlineData("pkg/refactor/rename.go", SourceFileRole.Implementation)]
    [InlineData("src/libraries/System.Collections/ref/System.Collections.cs", SourceFileRole.ReferenceAssembly)]
    [InlineData(@"lib\Shop\ref\Shop.cs", SourceFileRole.ReferenceAssembly)]
    [InlineData("src/Shop/Resources.Designer.cs", SourceFileRole.Generated)]
    [InlineData("src/Shop/Api.g.cs", SourceFileRole.Generated)]
    [InlineData("api/orders.pb.go", SourceFileRole.Generated)]
    [InlineData("proto/orders_pb2.py", SourceFileRole.Generated)]
    [InlineData("web/src/generated/client.ts", SourceFileRole.Generated)]
    [InlineData("samples/Demo/Program.cs", SourceFileRole.Sample)]
    [InlineData("examples/basic/main.go", SourceFileRole.Sample)]
    [InlineData("tests/Shop.Tests/OrderServiceTests.cs", SourceFileRole.Test)]
    [InlineData("src/tests/JIT/opt/Inline.cs", SourceFileRole.Test)]
    [InlineData("samples/tests/DemoTests.cs", SourceFileRole.Test)]
    [InlineData("", SourceFileRole.Implementation)]
    public void Roles_come_from_path_conventions(string path, SourceFileRole role) => Assert.Equal(role, SourceFileRoles.Classify(path));

    [Fact]
    public void Documentation_formats_are_documentation_wherever_they_are()
    {
        Assert.Equal(SourceFileRole.Documentation, SourceFileRoles.Classify("src/Shop/README.md", "markdown"));
        Assert.Equal(SourceFileRole.Documentation, SourceFileRoles.Classify("docs/design/gc.md", "markdown"));
        Assert.Equal(SourceFileRole.Implementation, SourceFileRoles.Classify("src/Shop/Cart.cs", "csharp"));
        Assert.Equal("referenceAssembly", SourceFileRoles.Name(SourceFileRole.ReferenceAssembly));
    }

    [Theory]
    [InlineData("{\"accessibility\":\"public\"}", 0)]
    [InlineData("{\"accessibility\":\"protected\"}", 0)]
    [InlineData(null, 1)]
    [InlineData("{\"language\":\"c\"}", 1)]
    [InlineData("{\"accessibility\":\"internal\"}", 2)]
    [InlineData("{\"accessibility\":\"private\"}", 3)]
    [InlineData("{\"accessibility\":\"private protected\"}", 3)]
    public void Visibility_ranks_the_public_surface_first(string? properties, int rank) => Assert.Equal(rank, GraphService.VisibilityRank(properties));

    [Theory]
    [InlineData("Dictionary", false)]
    [InlineData("TryInsert", false)]
    [InlineData("Collections.Generic.Dictionary", true)]
    [InlineData("table:sales.orders", true)]
    [InlineData("sales.orders", true)]
    [InlineData(".hidden", false)]
    public void Qualified_names_also_match_keys(string name, bool qualified) => Assert.Equal(qualified, GraphService.IsQualified(name));

    [Fact]
    public void The_implementation_outranks_reference_test_and_sample_definitions_of_the_same_name()
    {
        static EntityRecord Record(long id, string key, string kind, string name, string path, string? properties = Public) => new()
        {
            Id = id, ProjectId = "p", DocumentId = id, DocumentPath = path, SourceName = "code", Key = key, Kind = kind, Name = name,
            StartLine = 1, EndLine = 2, Certainty = Certainty.Verified, PropertiesJson = properties, Origin = "test",
        };
        var records = new[]
        {
            Record(1, "type:tests.list", "class", "List", "tests/Collections.Tests/ListTests.cs", "{\"accessibility\":\"internal\"}"),
            Record(2, "type:system.list", "class", "List", "src/Collections/ref/System.Collections.cs"),
            Record(3, "type:system.list", "class", "List", "src/Collections/src/List.cs"),
            Record(4, "field:system.cache.list", "field", "list", "src/Collections/src/Cache.cs", "{\"accessibility\":\"private\"}"),
            Record(5, "type:demo.list", "class", "List", "samples/Demo/List.cs"),
            Record(6, "type:system.listextensions", "class", "ListExtensions", "src/Collections/src/ListExtensions.cs"),
            Record(7, "constructor:system.list.#ctor", "constructor", "List", "src/Collections/src/List.cs"),
            Record(8, "type:system.sortedlist", "class", "SortedList", "src/Collections/src/SortedList.cs"),
        };
        var ranked = GraphService.Rank(records, "List");
        Assert.Equal(["type:system.list", "type:demo.list", "type:tests.list", "constructor:system.list.#ctor", "field:system.cache.list",
            "type:system.listextensions", "type:system.sortedlist"], ranked.Select(r => r.Key));
        // Defined in the reference-assembly source and in the implementation: located at the implementation.
        Assert.Equal("src/Collections/src/List.cs", ranked[0].PrimaryLocation.Path);
        Assert.Equal(2, ranked[0].Definitions);
    }
}
