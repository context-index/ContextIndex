// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Knowledge;
using static ContextIndex.UnitTests.Analyzers.Code.CodeTestHelper;
using static ContextIndex.UnitTests.Analyzers.Code.TreeSitter.TreeSitterTestHelper;

namespace ContextIndex.UnitTests.Analyzers.Code.TreeSitter;

/// <summary>Haskell and Julia, analyzed with Tree-sitter (their structural profiles are the per-file fallback).</summary>
public sealed class TreeSitterHaskellJuliaTests
{
    private static readonly string HaskellOrder = Lines(
        "module Shop.Order (Order(..), total) where",                         // 1
        "",                                                                    // 2
        "import qualified Data.Map as M",                                      // 3
        "import Shop.Store (Store, count)",                                    // 4
        "",                                                                    // 5
        "data Order = Order { items :: [Int], store :: Store } deriving (Show)", // 6
        "",                                                                    // 7
        "type Price = Int",                                                    // 8
        "",                                                                    // 9
        "class Priced a where",                                                // 10
        "  price :: a -> Int",                                                 // 11
        "",                                                                    // 12
        "instance Priced Order where",                                         // 13
        "  price o = total o",                                                 // 14
        "",                                                                    // 15
        "-- | The total.",                                                     // 16
        "total :: Order -> Int",                                               // 17
        "total (Order [] _) = 0",                                              // 18
        "total o = sum (items o) + count (store o) + helper 1",                // 19
        "  where",                                                             // 20
        "    helper x = x");                                                   // 21

    [Fact]
    public void Haskell_types_classes_instances_and_functions_with_all_their_equations()
    {
        const string M = "shop.order";
        var analysis = AnalyzeTree("src/Shop/Order.hs", HaskellOrder);
        analysis.HasEntity($"library:{M}", EntityKinds.Library, 1, 21);
        Assert.Equal("data", analysis.HasEntity($"type:{M}.order", EntityKinds.Class, 6, 6).Properties!["declaration"]);
        analysis.HasEntity($"type:{M}.price", "typedef", 8, 8);
        analysis.HasEntity($"type:{M}.priced", EntityKinds.Interface, 10, 11);
        Assert.Equal("false", analysis.HasEntity($"method:{M}.priced.price", EntityKinds.Method, 11, 11).Properties!["body"]);
        // An instance method belongs to the instance's type; the class is implemented.
        analysis.HasEntity($"method:{M}.order.price", EntityKinds.Method, 14, 14);
        analysis.HasRelation($"type:{M}.order", "type:priced", RelationKinds.Implements);
        // The signature and both equations; the where-bound helper is local.
        analysis.HasEntity($"function:{M}.total", EntityKinds.Function, 17, 21);
        Assert.DoesNotContain(analysis.Entities, e => e.Name == "helper");
        Assert.Contains(analysis.Chunks!, c => c.StartLine == 16 && c.HeadingPath == "total");
        Assert.Equal([$"method:{M}.order.price -> function:{M}.total"], analysis.Calls().Distinct());
        analysis.HasRelation($"library:{M}", "library:shop.store", RelationKinds.Imports);

        var graph = CallGraph(("src/Shop/Order.hs", HaskellOrder),
            ("src/Shop/Store.hs", Lines("module Shop.Store (Store, count) where", "", "data Store = Store Int", "", "count :: Store -> Int", "count (Store n) = n")),
            ("app/Main.hs", Lines("module Main where", "", "import Shop.Order", "import qualified Shop.Store as S", "",
                "main :: IO ()", "main = print (total undefined + S.count undefined)")));
        Assert.Equal([$"function:{M}.total -> function:shop.store.count"], graph["src/Shop/Order.hs"].Calls());
        Assert.Equal(["function:main.main -> function:shop.order.total", "function:main.main -> function:shop.store.count"], graph["app/Main.hs"].Calls());
    }

    private static readonly string JuliaShop = Lines(
        "module Shop",                                   // 1
        "using LinearAlgebra",                           // 2
        "include(\"store.jl\")",                         // 3
        "",                                              // 4
        "abstract type Item end",                        // 5
        "",                                              // 6
        "mutable struct Order <: Item",                  // 7
        "    items::Vector{Int}",                        // 8
        "    store::Store",                              // 9
        "end",                                           // 10
        "",                                              // 11
        "function total(o::Order)",                      // 12
        "    sum(o.items) + count(o.store) + helper(1)", // 13
        "end",                                           // 14
        "",                                              // 15
        "helper(x) = x + 1",                             // 16
        "",                                              // 17
        "Base.show(io::IO, o::Order) = print(io, total(o))", // 18
        "end");                                          // 19

    [Fact]
    public void Julia_modules_structs_short_and_long_functions_and_included_files()
    {
        const string M = "shop.shop";
        var analysis = AnalyzeTree("src/Shop.jl", JuliaShop);
        analysis.HasEntity($"namespace:{M}", EntityKinds.Namespace, 1, 19);
        analysis.HasEntity($"type:{M}.item", EntityKinds.Interface, 5, 5);
        Assert.Equal("mutable struct", analysis.HasEntity($"type:{M}.order", EntityKinds.Struct, 7, 10).Properties!["declaration"]);
        analysis.HasRelation($"type:{M}.order", "type:item", RelationKinds.Inherits);
        analysis.HasEntity($"function:{M}.total", EntityKinds.Function, 12, 14);
        analysis.HasEntity($"function:{M}.helper", EntityKinds.Function, 16, 16);
        analysis.HasEntity($"function:{M}.show", EntityKinds.Function, 18, 18); // a method of Base.show, keyed by its name
        Assert.Equal([$"function:{M}.show -> function:{M}.total", $"function:{M}.total -> function:{M}.helper"], analysis.Calls().Distinct());

        var graph = CallGraph(("src/Shop.jl", JuliaShop), ("src/store.jl", Lines("struct Store", "    n::Int", "end", "", "count(s::Store) = s.n")));
        Assert.Equal([$"function:{M}.total -> function:store.count"], graph["src/Shop.jl"].Calls());
    }

    [Fact]
    public void Haskell_and_julia_fall_back_to_their_structural_profiles()
    {
        // Broken syntax that hides a declaration: the structural analysis, with a diagnostic.
        var haskell = Lines("module A where", "", "total :: Int -> Int", "total x = (x +", "", "count :: Int", "count = 1");
        var raw = Raw("src/A.hs", haskell);
        if (raw.Diagnostics.Any(d => d.AnalyzerId == "tree-sitter")) Assert.Equal(Analyze("src/A.hs", haskell).Shape(), raw.Shape());
        else Assert.Contains(raw.Entities, e => e.Key == "function:a.count");
        var structural = Analyze("src/store.jl", Lines("struct Store", "    n::Int", "end", "", "function save(s)", "    s", "end"));
        structural.HasEntity("type:store.store", EntityKinds.Struct, 1, 3);
        structural.HasEntity("function:store.save", EntityKinds.Function, 5, 7);
    }
}
