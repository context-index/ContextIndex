using ContextIndex.Core.Knowledge;
using static ContextIndex.UnitTests.Analyzers.Code.CodeTestHelper;

namespace ContextIndex.UnitTests.Analyzers.Code;

/// <summary>Dockerfile, Makefile, CMake, Terraform, Protocol Buffers, GraphQL and batch files.</summary>
public sealed class BuildAndSchemaFileTests
{
    [Fact]
    public void Dockerfile_stages_are_sections_and_base_images_external_imports()
    {
        var analysis = Analyze("docker/Dockerfile", Lines(
            "# syntax=docker/dockerfile:1",
            "FROM node:20-alpine AS build",
            "WORKDIR /app",
            "COPY package*.json ./",
            "RUN npm ci",
            "",
            "FROM build AS test",
            "RUN npm test",
            "",
            "FROM nginx:1.27@sha256:abc AS runtime",
            "COPY --from=build /app/dist /usr/share/nginx/html",
            "EXPOSE 80"));
        Assert.Contains(analysis.Sections, s => s.Title == "FROM node:20-alpine AS build" && s.StartLine == 2 && s.EndLine == 5);
        Assert.Contains(analysis.Sections, s => s.Title.StartsWith("FROM nginx", StringComparison.Ordinal) && s.StartLine == 10 && s.EndLine == 12);
        Assert.Equal(["package:docker/node", "package:docker/nginx"], analysis.Imports());
        Assert.All(analysis.Relations, r => Assert.Equal(EntityKey.Document("src", "docker/Dockerfile"), r.FromKey));
        Assert.Contains(analysis.Chunks!, c => c.HeadingPath == "FROM node:20-alpine AS build");
    }

    [Fact]
    public void Makefile_targets_are_functions()
    {
        var analysis = Analyze("Makefile", Lines(
            ".PHONY: build test",
            "VERSION := 1.0",
            "",
            "build: deps",
            "\tgo build ./...",
            "",
            "test:",
            "\tgo test ./...",
            "include common.mk"));
        var build = analysis.HasEntity("function:makefile.build", EntityKinds.Function, 4, 5);
        Assert.Equal("target", build.Properties!["declaration"]);
        analysis.HasEntity("function:makefile.test", EntityKinds.Function, 7, 9);
        Assert.DoesNotContain(analysis.Entities, e => e.Name is "VERSION" or ".PHONY");
        Assert.Equal(["library:common"], analysis.Imports());
    }

    [Fact]
    public void CMake_functions_and_includes()
    {
        var analysis = Analyze("CMakeLists.txt", Lines(
            "cmake_minimum_required(VERSION 3.20)",
            "project(shop C)",
            "include(cmake/Warnings.cmake)",
            "",
            "function(add_shop_target name)",
            "  add_executable(${name} main.c)",
            "endfunction()"));
        analysis.HasEntity("function:cmakelists.add_shop_target", EntityKinds.Function, 5, 7);
        Assert.Equal(["library:cmake.warnings"], analysis.Imports());
    }

    [Fact]
    public void Terraform_blocks_are_sections_with_their_labels()
    {
        var analysis = Analyze("infra/main.tf", Lines(
            "terraform {",
            "  required_version = \">= 1.5\"",
            "}",
            "",
            "resource \"aws_s3_bucket\" \"logs\" {",
            "  bucket = \"logs-${var.env}\"",
            "  tags = {",
            "    Name = \"logs\"",
            "  }",
            "}",
            "",
            "variable \"env\" {",
            "  type = string",
            "}"));
        Assert.Contains(analysis.Sections, s => s.Title == "terraform" && s.StartLine == 1 && s.EndLine == 3);
        Assert.Contains(analysis.Sections, s => s.Title == "resource aws_s3_bucket logs" && s.StartLine == 5 && s.EndLine == 10);
        Assert.Contains(analysis.Sections, s => s.Title == "variable env" && s.StartLine == 12 && s.EndLine == 14);
        Assert.Contains(analysis.Chunks!, c => c.HeadingPath == "resource aws_s3_bucket logs");
    }

    [Fact]
    public void Protocol_buffers_messages_services_and_rpcs()
    {
        var analysis = Analyze("proto/shop/v1/order.proto", Lines(
            "syntax = \"proto3\";",
            "package shop.v1;",
            "import \"google/protobuf/timestamp.proto\";",
            "import \"shop/v1/common.proto\";",
            "",
            "message Order {",
            "  string id = 1;",
            "  message Line { int32 qty = 1; }",
            "}",
            "",
            "service OrderService {",
            "  rpc GetOrder (GetOrderRequest) returns (Order);",
            "}",
            "",
            "enum Status { STATUS_UNSPECIFIED = 0; }"));
        analysis.HasEntity("type:shop.v1.order", EntityKinds.Class, 6, 9);
        analysis.HasEntity("type:shop.v1.order.line", EntityKinds.Class, 8, 8);
        analysis.HasEntity("type:shop.v1.orderservice", EntityKinds.Interface, 11, 13);
        analysis.HasEntity("method:shop.v1.orderservice.getorder", EntityKinds.Method, 12, 12);
        analysis.HasEntity("type:shop.v1.status", EntityKinds.Enum, 15, 15);
        Assert.Equal(["package:proto/google.protobuf.timestamp", "library:shop.v1.common"], analysis.Imports());
        Assert.Contains(analysis.Entities, e => e.Key == "library:proto.shop.v1.order");
    }

    [Fact]
    public void GraphQL_schema_types()
    {
        var analysis = Analyze("schema/schema.graphql", Lines(
            "\"\"\"An order\"\"\"",
            "type Order implements Node {",
            "  id: ID!",
            "  lines: [Line!]!",
            "}",
            "input OrderInput { id: ID }",
            "enum Status { OPEN CLOSED }",
            "extend type Query { orders: [Order] }"));
        analysis.HasEntity("type:order", EntityKinds.Class, 2, 5);
        analysis.HasEntity("type:orderinput", EntityKinds.Class, 6, 6);
        analysis.HasEntity("type:status", EntityKinds.Enum, 7, 7);
        analysis.HasEntity("type:query", EntityKinds.Class, 8, 8);
        analysis.HasRelation("type:order", "type:node", RelationKinds.Implements);
    }

    [Fact]
    public void Batch_labels_are_sections()
    {
        var analysis = Analyze("build.cmd", Lines("@echo off", "call :build", "goto :eof", "", ":build", "dotnet build", "exit /b 0"));
        Assert.Contains(analysis.Sections, s => s.Title == "build" && s.StartLine == 5 && s.EndLine == 7);
    }
}
