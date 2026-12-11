// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Knowledge;
using static ContextIndex.UnitTests.Analyzers.Code.CodeTestHelper;

namespace ContextIndex.UnitTests.Analyzers.Code;

/// <summary>PHP, Ruby, shell, PowerShell, Lua, Perl and C# scripts.</summary>
public sealed class ScriptLanguageTests
{
    [Fact]
    public void Php_namespaces_classes_attributes_and_use_statements()
    {
        var analysis = Analyze("app/Http/Controllers/UserController.php", Lines(
            "<?php",                                                         // 1
            "namespace App\\Http\\Controllers;",                             // 2
            "",                                                              // 3
            "use App\\Models\\User;",                                        // 4
            "use Illuminate\\Support\\{Arr, Str};",                          // 5
            "require_once __DIR__ . '/helpers.php';",                        // 6
            "",                                                              // 7
            "#[Route('/users')]",                                            // 8
            "final class UserController extends Controller implements HasMiddleware", // 9
            "{",                                                             // 10
            "    use Authorizes;",                                           // 11
            "",                                                              // 12
            "    public function index(Request $request): array",            // 13
            "    {",                                                         // 14
            "        # function fake() in a comment",                        // 15
            "        return User::all();",                                   // 16
            "    }",                                                         // 17
            "",                                                              // 18
            "    private static function helper(): void {}",                 // 19
            "}",                                                             // 20
            "",                                                              // 21
            "function global_helper() { return 1; }",                        // 22
            "",                                                              // 23
            "interface HasMiddleware { public function middleware(); }",     // 24
            "trait Authorizes { }",                                          // 25
            "enum Role: string { case Admin = 'admin'; }"));                 // 26
        const string P = "app.http.controllers";
        var controller = analysis.HasEntity($"type:{P}.usercontroller", EntityKinds.Class, 8, 20);
        Assert.Equal("App.Http.Controllers", controller.Properties!["namespace"]);
        analysis.HasEntity($"method:{P}.usercontroller.index", EntityKinds.Method, 13, 17);
        analysis.HasEntity($"method:{P}.usercontroller.helper", EntityKinds.Method, 19, 19);
        analysis.HasEntity($"function:{P}.global_helper", EntityKinds.Function, 22, 22);
        analysis.HasEntity($"type:{P}.hasmiddleware", EntityKinds.Interface, 24, 24);
        analysis.HasEntity($"type:{P}.authorizes", EntityKinds.Mixin, 25, 25);
        analysis.HasEntity($"type:{P}.role", EntityKinds.Enum, 26, 26);
        Assert.DoesNotContain(analysis.Entities, e => e.Name == "fake");
        analysis.HasRelation($"type:{P}.usercontroller", "type:controller", RelationKinds.Inherits);
        analysis.HasRelation($"type:{P}.usercontroller", "type:hasmiddleware", RelationKinds.Implements);
        Assert.Equal(["type:app.models.user", "type:illuminate.support.arr", "type:illuminate.support.str", "library:app.http.controllers.helpers", "type:authorizes"], analysis.Imports());
    }

    [Fact]
    public void Ruby_modules_classes_and_keyword_blocks()
    {
        var analysis = Analyze("app/models/order.rb", Lines(
            "require 'json'",                                  // 1
            "require_relative '../lib/helpers'",               // 2
            "",                                                // 3
            "module Shop",                                     // 4
            "  class Order < ApplicationRecord",               // 5
            "    has_many :lines",                             // 6
            "",                                                // 7
            "    def total",                                   // 8
            "      lines.sum(&:price) if lines.any?",          // 9
            "    end",                                         // 10
            "",                                                // 11
            "    def self.find_open",                          // 12
            "      where(state: 'open').each do |o|",          // 13
            "        puts o",                                  // 14
            "      end",                                       // 15
            "    end",                                         // 16
            "",                                                // 17
            "    def paid? = state == \"paid\"",               // 18
            "",                                                // 19
            "    def ship!",                                   // 20
            "      if state == 'paid'",                        // 21
            "        update(state: 'shipped')",                // 22
            "      end",                                       // 23
            "      x = <<~SQL",                                // 24
            "        def not_a_method",                        // 25
            "      SQL",                                       // 26
            "    end",                                         // 27
            "  end",                                           // 28
            "end"));                                           // 29
        analysis.HasEntity("namespace:shop", EntityKinds.Namespace, 4, 29);
        analysis.HasEntity("type:shop.order", EntityKinds.Class, 5, 28);
        analysis.HasEntity("method:shop.order.total", EntityKinds.Method, 8, 10);
        analysis.HasEntity("method:shop.order.find_open", EntityKinds.Method, 12, 16);
        analysis.HasEntity("method:shop.order.paid?", EntityKinds.Method, 18, 18);
        analysis.HasEntity("method:shop.order.ship!", EntityKinds.Method, 20, 27);
        Assert.DoesNotContain(analysis.Entities, e => e.Name == "not_a_method");
        analysis.HasRelation("type:shop.order", "type:applicationrecord", RelationKinds.Inherits);
        Assert.Equal(["library:json", "library:helpers"], analysis.Imports());
    }

    [Fact]
    public void Shell_scripts_are_detected_by_shebang_and_heredocs_are_masked()
    {
        var analysis = Analyze("scripts/deploy", Lines(
            "#!/usr/bin/env bash",                     // 1
            "set -euo pipefail",                       // 2
            "source \"$(dirname \"$0\")/lib.sh\"",     // 3
            ". ./common.sh",                           // 4
            "",                                        // 5
            "# Deploys the app.",                      // 6
            "deploy() {",                              // 7
            "  local target=\"${1:-prod}\"",           // 8
            "  echo \"deploying {\"",                  // 9
            "  if [ \"$#\" -gt 1 ]; then",             // 10
            "    echo 'many }'",                       // 11
            "  fi",                                    // 12
            "}",                                       // 13
            "",                                        // 14
            "function cleanup {",                      // 15
            "  rm -rf \"$TMP\"",                       // 16
            "}",                                       // 17
            "",                                        // 18
            "cat <<EOF",                               // 19
            "deploy() { fake",                         // 20
            "EOF",                                     // 21
            "",                                        // 22
            "deploy \"$@\""));                         // 23
        analysis.HasEntity("function:scripts.deploy.deploy", EntityKinds.Function, 7, 13);
        analysis.HasEntity("function:scripts.deploy.cleanup", EntityKinds.Function, 15, 17);
        Assert.Equal(2, analysis.Entities.Count(e => e.Kind == EntityKinds.Function));
        Assert.Equal(["library:scripts.common"], analysis.Imports());
        Assert.Equal("shell", analysis.Entity("library:scripts.deploy").Properties!["language"]);
    }

    [Fact]
    public void PowerShell_functions_classes_and_block_comments()
    {
        var analysis = Analyze("tools/Orders.ps1", Lines(
            "using module .\\Helpers.psm1",                  // 1
            "Import-Module Az.Accounts",                     // 2
            ". \"$PSScriptRoot\\Common.ps1\"",               // 3
            "",                                              // 4
            "<#",                                            // 5
            ".SYNOPSIS",                                     // 6
            "function Fake-Thing { }",                       // 7
            "#>",                                            // 8
            "function Get-Order {",                          // 9
            "    [CmdletBinding()]",                         // 10
            "    param([string]$Id)",                        // 11
            "    Write-Output \"order {\"",                  // 12
            "}",                                             // 13
            "",                                              // 14
            "class OrderService : BaseService {",            // 15
            "    [string]$Name",                             // 16
            "    OrderService([string]$name) {",             // 17
            "        $this.Name = $name",                    // 18
            "    }",                                         // 19
            "    [void] Save([object]$order) {",             // 20
            "        Write-Host 'saving'",                   // 21
            "    }",                                         // 22
            "}",                                             // 23
            "",                                              // 24
            "enum Status { Open; Closed }"));                // 25
        analysis.HasEntity("function:tools.orders.get-order", EntityKinds.Function, 9, 13);
        analysis.HasEntity("type:tools.orders.orderservice", EntityKinds.Class, 15, 23);
        analysis.HasEntity("constructor:tools.orders.orderservice.orderservice", EntityKinds.Constructor, 17, 19);
        analysis.HasEntity("method:tools.orders.orderservice.save", EntityKinds.Method, 20, 22);
        analysis.HasEntity("type:tools.orders.status", EntityKinds.Enum, 25, 25);
        Assert.DoesNotContain(analysis.Entities, e => e.Name == "Fake-Thing");
        analysis.HasRelation("type:tools.orders.orderservice", "type:baseservice", RelationKinds.Inherits);
        Assert.Equal(["library:tools.helpers", "library:az_accounts", "library:tools.common"], analysis.Imports());
    }

    [Fact]
    public void Lua_functions_with_owner_tables_and_keyword_ends()
    {
        var analysis = Analyze("app/store.lua", Lines(
            "local json = require(\"cjson\")",          // 1
            "local util = require \"app.util\"",        // 2
            "local M = {}",                             // 3
            "",                                         // 4
            "--[[ function fake() end ]]",              // 5
            "function M.new(opts)",                     // 6
            "  local self = setmetatable({}, M)",       // 7
            "  if opts then",                           // 8
            "    for k, v in pairs(opts) do self[k] = v end", // 9
            "  end",                                    // 10
            "  return self",                            // 11
            "end",                                      // 12
            "",                                         // 13
            "function M:save()",                        // 14
            "  repeat",                                 // 15
            "    local ok = true",                      // 16
            "  until ok",                               // 17
            "end",                                      // 18
            "",                                         // 19
            "local function helper() return 1 end",     // 20
            "",                                         // 21
            "M.format = function(x)",                   // 22
            "  return tostring(x)",                     // 23
            "end",                                      // 24
            "",                                         // 25
            "return M"));                               // 26
        analysis.HasEntity("method:app.store.m.new", EntityKinds.Method, 6, 12);
        analysis.HasEntity("method:app.store.m.save", EntityKinds.Method, 14, 18);
        analysis.HasEntity("function:app.store.helper", EntityKinds.Function, 20, 20);
        analysis.HasEntity("method:app.store.m.format", EntityKinds.Method, 22, 24);
        Assert.DoesNotContain(analysis.Entities, e => e.Name == "fake");
        Assert.Equal(["library:cjson", "library:app.util"], analysis.Imports());
    }

    [Fact]
    public void Perl_packages_and_subs()
    {
        var analysis = Analyze("lib/Shop/Order.pm", Lines(
            "package Shop::Order;",
            "use strict;",
            "use JSON::PP;",
            "",
            "sub new {",
            "    my ($class, %args) = @_;",
            "    return bless {%args}, $class;",
            "}",
            "",
            "=pod",
            "sub fake { }",
            "=cut",
            "",
            "1;"));
        analysis.HasEntity("function:shop.order.new", EntityKinds.Function, 5, 8);
        Assert.DoesNotContain(analysis.Entities, e => e.Name == "fake");
        Assert.Equal(["library:json.pp"], analysis.Imports());
        Assert.Contains(analysis.Entities, e => e.Key == "library:shop.order");
    }

    [Fact]
    public void CSharp_scripts_are_analyzed_structurally()
    {
        var analysis = Analyze("scripts/build.csx", Lines(
            "#r \"nuget: Newtonsoft.Json, 13.0.1\"",
            "#load \"helpers.csx\"",
            "using System.Net.Http;",
            "",
            "public class Greeter : IGreeter",
            "{",
            "    public string Greet(string name) => $\"Hello {name}\";",
            "}",
            "",
            "static int Add(int a, int b)",
            "{",
            "    return a + b;",
            "}"));
        analysis.HasEntity("type:greeter", EntityKinds.Class, 5, 8);
        analysis.HasEntity("method:greeter.greet", EntityKinds.Method, 7, 7);
        analysis.HasEntity("function:add", EntityKinds.Function, 10, 13);
        analysis.HasRelation("type:greeter", "type:igreeter", RelationKinds.Implements);
        Assert.Equal(["package:nuget/newtonsoft.json", "library:scripts.helpers"], analysis.Imports());
    }
}
