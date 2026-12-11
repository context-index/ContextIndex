// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using System.Text;
using static ContextIndex.Showcase.Corpus.Naming;

namespace ContextIndex.Showcase.Corpus;

/// <summary>
/// Generates the bulk of a demo project's sources from its domain types: idiomatic, plausible files per stack (C# services with EF Core
/// and minimal APIs, SQL migrations, React/TypeScript features, Go handlers, Python jobs with SQL models, Flutter screens). The handwritten
/// files under <c>tools/showcase/corpus/&lt;project&gt;</c> (ADRs, runbooks, the code the screenshots search for) are copied on top.
/// </summary>
public static class DemoSourceWriter
{
    public static void Write(DemoProject project, string root)
    {
        var files = project.Stack switch
        {
            DemoStack.DotNetService => DotNet(project),
            DemoStack.ReactApp => React(project),
            DemoStack.GoService => Go(project),
            DemoStack.PythonPipeline => Python(project),
            DemoStack.ComponentLibrary => Components(project),
            DemoStack.FlutterApp => Flutter(project),
            _ => throw new ArgumentOutOfRangeException(nameof(project)),
        };
        foreach (var (path, content) in files)
        {
            var target = Path.Combine(root, path.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllText(target, content.ReplaceLineEndings("\n"));
        }
    }

    private static string Table(DemoType type) => Plural(Snake(type.Name));

    // ---------------------------------------------------------------- .NET service

    private static IEnumerable<(string, string)> DotNet(DemoProject p)
    {
        var ns = p.Namespace;
        yield return ($"src/{ns}.Api/{ns}.Api.csproj", $"""
            <Project Sdk="Microsoft.NET.Sdk.Web">
              <PropertyGroup>
                <TargetFramework>net10.0</TargetFramework>
                <Nullable>enable</Nullable>
                <ImplicitUsings>enable</ImplicitUsings>
              </PropertyGroup>
              <ItemGroup>
                <ProjectReference Include="..\{ns}.Core\{ns}.Core.csproj" />
                <ProjectReference Include="..\{ns}.Infrastructure\{ns}.Infrastructure.csproj" />
              </ItemGroup>
            </Project>
            """);
        yield return ($"src/{ns}.Api/Program.cs", $$"""
            using {{ns}}.Api.Endpoints;
            using {{ns}}.Core.Services;
            using {{ns}}.Infrastructure.Data;
            using Microsoft.EntityFrameworkCore;

            var builder = WebApplication.CreateBuilder(args);
            builder.Services.AddDbContext<{{ns}}DbContext>(o => o.UseNpgsql(builder.Configuration.GetConnectionString("{{ns}}")));
            builder.Services.AddProblemDetails();
            builder.Services.AddHealthChecks().AddDbContextCheck<{{ns}}DbContext>();
            {{string.Join("\n", p.Types.Select(t => $"builder.Services.AddScoped<I{t.Name}Repository, {t.Name}Repository>();\nbuilder.Services.AddScoped<{t.Name}Service>();"))}}

            var app = builder.Build();
            app.UseExceptionHandler();
            app.MapHealthChecks("/health");
            {{string.Join("\n", p.Types.Select(t => $"app.Map{t.Name}Endpoints();"))}}
            app.Run();
            """);
        yield return ($"src/{ns}.Infrastructure/Data/{ns}DbContext.cs", $$"""
            using {{ns}}.Core.Domain;
            using Microsoft.EntityFrameworkCore;

            namespace {{ns}}.Infrastructure.Data;

            /// <summary>EF Core context of the {{p.Name}} database (schema <c>{{Snake(ns)}}</c>).</summary>
            public sealed class {{ns}}DbContext(DbContextOptions<{{ns}}DbContext> options) : DbContext(options)
            {
            {{string.Join("\n", p.Types.Select(t => $"    public DbSet<{t.Name}> {Plural(t.Name)} => Set<{t.Name}>();"))}}

                protected override void OnModelCreating(ModelBuilder modelBuilder)
                {
                    modelBuilder.HasDefaultSchema("{{Snake(ns)}}");
            {{string.Join("\n", p.Types.Select(t => $"        modelBuilder.Entity<{t.Name}>().ToTable(\"{Table(t)}\");"))}}
                    base.OnModelCreating(modelBuilder);
                }
            }
            """);
        var migration = 1;
        foreach (var t in p.Types)
        {
            yield return ($"src/{ns}.Core/Domain/{t.Name}.cs", DotNetEntity(ns, t));
            yield return ($"src/{ns}.Core/Services/{t.Name}Service.cs", DotNetService(ns, t));
            yield return ($"src/{ns}.Infrastructure/Data/{t.Name}Repository.cs", DotNetRepository(ns, t));
            yield return ($"src/{ns}.Api/Endpoints/{t.Name}Endpoints.cs", DotNetEndpoints(ns, t));
            yield return ($"tests/{ns}.Tests/{t.Name}ServiceTests.cs", DotNetTests(ns, t));
            yield return ($"db/migrations/V{migration++:000}__create_{Table(t)}.sql", SqlTable(Snake(ns), t));
        }
    }

    private static string CsType(DemoType owner, DemoField f) => f.Type switch
    {
        "id" => "Guid",
        "string" or "text" => "string",
        "decimal" => "decimal",
        "int" => "int",
        "bool" => "bool",
        "datetime" => "DateTimeOffset?",
        "date" => "DateOnly",
        _ when f.IsRef => "Guid",
        _ when f.IsEnum => owner.Name + f.Name,
        _ => "string",
    };

    private static string DotNetEntity(string ns, DemoType t)
    {
        var enums = t.Fields.Where(f => f.IsEnum).Select(f => $$"""

            public enum {{t.Name}}{{f.Name}}
            {
                {{string.Join(",\n    ", f.EnumValues)}},
            }
            """);
        var props = t.Fields.Select(f => f.Type == "string" || f.Type == "text"
            ? $"    public required {CsType(t, f)} {f.Name} {{ get; set; }}"
            : $"    public {CsType(t, f)} {f.Name} {{ get; set; }}");
        var status = t.Fields.FirstOrDefault(f => f.IsEnum && f.Name == "Status");
        var transition = status is null ? "" : $$"""


                /// <summary>Moves the {{Words(t.Name)}} to <paramref name="next"/>; terminal states cannot change again.</summary>
                public void TransitionTo({{t.Name}}Status next)
                {
                    if (Status == next) return;
                    if (Status is {{t.Name}}Status.{{status.EnumValues[^1]}})
                        throw new InvalidOperationException($"{{t.Name}} {Id} is {Status} and cannot become {next}.");
                    Status = next;
                }
            """;
        return $$"""
            namespace {{ns}}.Core.Domain;

            /// <summary>{{t.Purpose}}.</summary>
            public sealed class {{t.Name}}
            {
            {{string.Join("\n", props)}}{{transition}}
            }
            {{string.Concat(enums)}}
            """;
    }

    private static string DotNetService(string ns, DemoType t)
    {
        var name = t.Name;
        var var = Camel(name);
        var amount = t.Fields.FirstOrDefault(f => f.Type == "decimal");
        var validation = amount is null ? "" : $$"""
                    if (request.{{amount.Name}} < 0)
                        throw new ValidationException("{{Camel(amount.Name)}}", "{{Words(amount.Name)}} must not be negative.");

            """;
        var required = t.Fields.Where(f => f.Type == "string").ToList();
        var assignments = t.Fields.Where(f => f.Type != "id").Select(f => $"            {f.Name} = request.{f.Name},");
        return $$"""
            using {{ns}}.Core.Domain;
            using Microsoft.Extensions.Logging;

            namespace {{ns}}.Core.Services;

            /// <summary>Use cases of {{Words(Plural(name))}}: {{t.Purpose.ToLowerInvariant()}}.</summary>
            public sealed class {{name}}Service(I{{name}}Repository repository, TimeProvider clock, ILogger<{{name}}Service> logger)
            {
                public Task<{{name}}?> FindAsync(Guid id, CancellationToken cancellationToken) => repository.FindAsync(id, cancellationToken);

                public Task<IReadOnlyList<{{name}}>> ListAsync(int page, int pageSize, CancellationToken cancellationToken)
                {
                    if (pageSize is < 1 or > 200) throw new ValidationException("pageSize", "Page size must be between 1 and 200.");
                    return repository.ListAsync(Math.Max(page, 1), pageSize, cancellationToken);
                }

                public async Task<{{name}}> CreateAsync(Create{{name}}Request request, CancellationToken cancellationToken)
                {
            {{validation}}{{string.Join("", required.Take(2).Select(f => $"        if (string.IsNullOrWhiteSpace(request.{f.Name})) throw new ValidationException(\"{Camel(f.Name)}\", \"{Words(f.Name)} is required.\");\n"))}}        var {{var}} = new {{name}}
                    {
                        Id = Guid.CreateVersion7(clock.GetUtcNow()),
            {{string.Join("\n", assignments)}}
                    };
                    await repository.AddAsync({{var}}, cancellationToken);
                    logger.LogInformation("Created {{Words(name)}} {Id}", {{var}}.Id);
                    return {{var}};
                }
            }

            public sealed record Create{{name}}Request({{string.Join(", ", t.Fields.Where(f => f.Type != "id").Select(f => $"{CsType(t, f)} {f.Name}"))}});
            """;
    }

    private static string DotNetRepository(string ns, DemoType t) => $$"""
        using {{ns}}.Core.Domain;
        using {{ns}}.Core.Services;
        using Microsoft.EntityFrameworkCore;

        namespace {{ns}}.Infrastructure.Data;

        public interface I{{t.Name}}Repository
        {
            Task<{{t.Name}}?> FindAsync(Guid id, CancellationToken cancellationToken);
            Task<IReadOnlyList<{{t.Name}}>> ListAsync(int page, int pageSize, CancellationToken cancellationToken);
            Task AddAsync({{t.Name}} entity, CancellationToken cancellationToken);
        }

        /// <summary>Stores {{Words(Plural(t.Name))}} in <c>{{Snake(ns)}}.{{Table(t)}}</c>.</summary>
        public sealed class {{t.Name}}Repository({{ns}}DbContext db) : I{{t.Name}}Repository
        {
            public Task<{{t.Name}}?> FindAsync(Guid id, CancellationToken cancellationToken) =>
                db.{{Plural(t.Name)}}.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

            public async Task<IReadOnlyList<{{t.Name}}>> ListAsync(int page, int pageSize, CancellationToken cancellationToken) =>
                await db.{{Plural(t.Name)}}.AsNoTracking().OrderByDescending(x => x.Id).Skip((page - 1) * pageSize).Take(pageSize).ToListAsync(cancellationToken);

            public async Task AddAsync({{t.Name}} entity, CancellationToken cancellationToken)
            {
                db.{{Plural(t.Name)}}.Add(entity);
                await db.SaveChangesAsync(cancellationToken);
            }
        }
        """;

    private static string DotNetEndpoints(string ns, DemoType t)
    {
        var route = "/v1/" + Kebab(Plural(t.Name));
        return $$"""
            using {{ns}}.Core.Services;

            namespace {{ns}}.Api.Endpoints;

            public static class {{t.Name}}Endpoints
            {
                public static IEndpointRouteBuilder Map{{t.Name}}Endpoints(this IEndpointRouteBuilder app)
                {
                    var group = app.MapGroup("{{route}}").WithTags("{{Title(Words(Plural(t.Name)))}}").RequireAuthorization();
                    group.MapGet("/", (int? page, int? pageSize, {{t.Name}}Service service, CancellationToken ct) =>
                        service.ListAsync(page ?? 1, pageSize ?? 50, ct));
                    group.MapGet("/{id:guid}", async (Guid id, {{t.Name}}Service service, CancellationToken ct) =>
                        await service.FindAsync(id, ct) is { } found ? Results.Ok(found) : Results.NotFound());
                    group.MapPost("/", async (Create{{t.Name}}Request request, {{t.Name}}Service service, CancellationToken ct) =>
                    {
                        var created = await service.CreateAsync(request, ct);
                        return Results.Created($"{{route}}/{created.Id}", created);
                    });
                    return app;
                }
            }
            """;
    }

    private static string DotNetTests(string ns, DemoType t) => $$"""
        using {{ns}}.Core.Services;
        using Microsoft.Extensions.Logging.Abstractions;
        using Microsoft.Extensions.Time.Testing;

        namespace {{ns}}.Tests;

        public sealed class {{t.Name}}ServiceTests
        {
            private readonly InMemory{{t.Name}}Repository repository = new();
            private readonly {{t.Name}}Service service;

            public {{t.Name}}ServiceTests() =>
                service = new {{t.Name}}Service(repository, new FakeTimeProvider(DateTimeOffset.Parse("2026-03-02T09:00:00Z")), NullLogger<{{t.Name}}Service>.Instance);

            [Fact]
            public async Task Rejects_page_sizes_outside_the_allowed_range()
            {
                await Assert.ThrowsAsync<ValidationException>(() => service.ListAsync(1, 500, CancellationToken.None));
            }

            [Fact]
            public async Task Lists_the_newest_{{Snake(Plural(t.Name))}}_first()
            {
                var page = await service.ListAsync(1, 20, CancellationToken.None);
                Assert.Equal(page.OrderByDescending(x => x.Id), page);
            }
        }
        """;

    private static string SqlType(DemoField f) => f.Type switch
    {
        "id" => "uuid primary key",
        "string" => "varchar(200) not null",
        "text" => "text",
        "decimal" => "numeric(18, 2) not null",
        "int" => "integer not null default 0",
        "bool" => "boolean not null default false",
        "datetime" => "timestamptz",
        "date" => "date",
        _ when f.IsEnum => $"varchar(32) not null check ({Snake(f.Name)} in ({string.Join(", ", f.EnumValues.Select(v => $"'{Snake(v)}'"))}))",
        _ => "text",
    };

    private static string SqlTable(string schema, DemoType t)
    {
        var lines = t.Fields.Select(f => f.IsRef
            ? $"    {Snake(f.Name)} uuid not null references {schema}.{Plural(Snake(f.RefTarget))} ({Snake(f.RefTarget.Contains('_') ? f.RefTarget[..^1] + "_id" : "id")})"
            : $"    {Snake(f.Name)} {SqlType(f)}");
        var indexes = t.Fields.Where(f => f.IsRef || f.Type == "datetime").Take(2)
            .Select(f => $"create index ix_{Table(t)}_{Snake(f.Name)} on {schema}.{Table(t)} ({Snake(f.Name)});");
        return $"""
            -- {t.Purpose}.
            create table {schema}.{Table(t)}
            (
            {string.Join(",\n", lines)}
            );

            {string.Join("\n", indexes)}
            """;
    }

    // ---------------------------------------------------------------- React app

    private static string TsType(DemoField f) => f.Type switch
    {
        "decimal" or "int" => "number",
        "bool" => "boolean",
        _ when f.IsEnum => string.Join(" | ", f.EnumValues.Select(v => $"\"{v}\"")),
        _ => "string",
    };

    private static IEnumerable<(string, string)> React(DemoProject p)
    {
        yield return ("package.json", """
            {
              "name": "customer-portal",
              "private": true,
              "type": "module",
              "scripts": { "dev": "vite", "build": "tsc -b && vite build", "test": "vitest" },
              "dependencies": { "@tanstack/react-query": "^5.59.0", "react": "^19.0.0", "react-dom": "^19.0.0", "react-router-dom": "^7.1.0" },
              "devDependencies": { "typescript": "^5.7.0", "vite": "^6.0.0", "vitest": "^2.1.0" }
            }
            """);
        yield return ("src/api/client.ts", """
            /** Thin fetch wrapper: JSON, bearer token from the session and RFC 7807 problems as errors. */
            export class ApiError extends Error {
              constructor(public readonly status: number, public readonly title: string, public readonly detail?: string) {
                super(detail ?? title);
              }
            }

            export async function apiGet<T>(path: string, signal?: AbortSignal): Promise<T> {
              const response = await fetch(`/api${path}`, { headers: { Accept: "application/json" }, credentials: "include", signal });
              if (!response.ok) {
                const problem = await response.json().catch(() => ({ title: response.statusText }));
                throw new ApiError(response.status, problem.title, problem.detail);
              }
              return (await response.json()) as T;
            }

            export interface Page<T> {
              items: T[];
              total: number;
              page: number;
            }
            """);
        foreach (var t in p.Types)
        {
            var feature = Kebab(Plural(t.Name));
            var plural = Plural(t.Name);
            yield return ($"src/features/{feature}/types.ts", $$"""
                /** {{t.Purpose}}. */
                export interface {{t.Name}} {
                {{string.Join("\n", t.Fields.Select(f => $"  {f.Name}: {TsType(f)};"))}}
                }
                """);
            yield return ($"src/features/{feature}/use{plural}.ts", $$"""
                import { useQuery } from "@tanstack/react-query";
                import { apiGet, type Page } from "../../api/client";
                import type { {{t.Name}} } from "./types";

                /** Loads one page of {{Words(plural)}}; cached for a minute, refetched when the window regains focus. */
                export function use{{plural}}(page = 1) {
                  return useQuery({
                    queryKey: ["{{feature}}", page],
                    queryFn: ({ signal }) => apiGet<Page<{{t.Name}}>>(`/{{feature}}?page=${page}`, signal),
                    staleTime: 60_000,
                  });
                }
                """);
            var columns = t.Fields.Where(f => f.Type != "id").Take(4).ToList();
            yield return ($"src/features/{feature}/{t.Name}List.tsx", $$"""
                import { use{{plural}} } from "./use{{plural}}";
                import { EmptyState, ErrorState, Skeleton, Table } from "@acme/design-system";

                export function {{t.Name}}List() {
                  const { data, error, isPending, refetch } = use{{plural}}();
                  if (isPending) return <Skeleton rows={5} />;
                  if (error) return <ErrorState message={error.message} onRetry={() => refetch()} />;
                  if (data.items.length === 0) return <EmptyState title="No {{Words(plural)}} yet" />;
                  return (
                    <Table caption="{{Title(Words(plural))}}">
                      <thead>
                        <tr>{{string.Concat(columns.Select(c => $"<th scope=\"col\">{Title(Words(c.Name))}</th>"))}}</tr>
                      </thead>
                      <tbody>
                        {data.items.map((item) => (
                          <tr key={item.id}>{{string.Concat(columns.Select(c => $"<td>{{String(item.{c.Name})}}</td>"))}}</tr>
                        ))}
                      </tbody>
                    </Table>
                  );
                }
                """);
            yield return ($"src/features/{feature}/{t.Name}List.test.tsx", $$"""
                import { render, screen } from "@testing-library/react";
                import { describe, expect, it } from "vitest";
                import { {{t.Name}}List } from "./{{t.Name}}List";
                import { withQueryClient, mockApi } from "../../test/utils";

                describe("{{t.Name}}List", () => {
                  it("shows an empty state without {{Words(plural)}}", async () => {
                    mockApi("/{{feature}}?page=1", { items: [], total: 0, page: 1 });
                    render(withQueryClient(<{{t.Name}}List />));
                    expect(await screen.findByText("No {{Words(plural)}} yet")).toBeVisible();
                  });
                });
                """);
        }
    }

    // ---------------------------------------------------------------- Go service

    private static string GoType(DemoType owner, DemoField f) => f.Type switch
    {
        "decimal" => "float64",
        "int" => "int",
        "bool" => "bool",
        "datetime" or "date" => "time.Time",
        _ when f.IsEnum => owner.Name + f.Name,
        _ => "string",
    };

    private static IEnumerable<(string, string)> Go(DemoProject p)
    {
        yield return ("go.mod", """
            module example.com/fleet-tracking-api

            go 1.23

            require (
            	github.com/go-chi/chi/v5 v5.1.0
            	github.com/jackc/pgx/v5 v5.7.1
            )
            """);
        yield return ("cmd/fleet-api/main.go", $$"""
            package main

            import (
            	"context"
            	"log/slog"
            	"net/http"
            	"os"

            	"github.com/go-chi/chi/v5"
            	"github.com/jackc/pgx/v5/pgxpool"

            {{string.Join("\n", p.Types.Select(t => $"\t\"example.com/fleet-tracking-api/internal/{Snake(t.Name).Replace("_", "")}\""))}}
            )

            func main() {
            	ctx := context.Background()
            	pool, err := pgxpool.New(ctx, os.Getenv("DATABASE_URL"))
            	if err != nil {
            		slog.Error("connect database", "err", err)
            		os.Exit(1)
            	}
            	defer pool.Close()

            	r := chi.NewRouter()
            {{string.Join("\n", p.Types.Select(t => $"\t{Snake(t.Name).Replace("_", "")}.Routes(r, {Snake(t.Name).Replace("_", "")}.NewStore(pool))"))}}
            	slog.Info("listening", "addr", ":8080")
            	if err := http.ListenAndServe(":8080", r); err != nil {
            		slog.Error("serve", "err", err)
            	}
            }
            """);
        var migration = 1;
        foreach (var t in p.Types)
        {
            var pkg = Snake(t.Name).Replace("_", "");
            var enums = t.Fields.Where(f => f.IsEnum).Select(f => $$"""

                // {{t.Name}}{{f.Name}} is the {{Words(f.Name)}} of a {{Words(t.Name)}}.
                type {{t.Name}}{{f.Name}} string

                const (
                {{string.Join("\n", f.EnumValues.Select(v => $"\t{t.Name}{f.Name}{v} {t.Name}{f.Name} = \"{Snake(v)}\""))}}
                )
                """);
            yield return ($"internal/{pkg}/model.go", $$"""
                package {{pkg}}

                import "time"

                // {{t.Name}}: {{t.Purpose.ToLowerInvariant()}}.
                type {{t.Name}} struct {
                {{string.Join("\n", t.Fields.Select(f => $"\t{f.Name} {GoType(t, f)} `json:\"{Camel(f.Name)}\" db:\"{Snake(f.Name)}\"`"))}}
                }
                {{string.Concat(enums)}}
                """);
            var cols = string.Join(", ", t.Fields.Select(f => Snake(f.Name)));
            yield return ($"internal/{pkg}/store.go", $$"""
                package {{pkg}}

                import (
                	"context"
                	"errors"

                	"github.com/jackc/pgx/v5"
                	"github.com/jackc/pgx/v5/pgxpool"
                )

                // ErrNotFound is returned when no {{Words(t.Name)}} has the requested ID.
                var ErrNotFound = errors.New("{{Words(t.Name)}} not found")

                // Store reads and writes {{Words(Plural(t.Name))}} in fleet.{{Table(t)}}.
                type Store struct{ pool *pgxpool.Pool }

                func NewStore(pool *pgxpool.Pool) *Store { return &Store{pool: pool} }

                func (s *Store) Get(ctx context.Context, id string) ({{t.Name}}, error) {
                	rows, err := s.pool.Query(ctx, `select {{cols}} from fleet.{{Table(t)}} where id = $1`, id)
                	if err != nil {
                		return {{t.Name}}{}, err
                	}
                	item, err := pgx.CollectOneRow(rows, pgx.RowToStructByName[{{t.Name}}])
                	if errors.Is(err, pgx.ErrNoRows) {
                		return {{t.Name}}{}, ErrNotFound
                	}
                	return item, err
                }

                func (s *Store) List(ctx context.Context, limit int) ([]{{t.Name}}, error) {
                	rows, err := s.pool.Query(ctx, `select {{cols}} from fleet.{{Table(t)}} order by id desc limit $1`, limit)
                	if err != nil {
                		return nil, err
                	}
                	return pgx.CollectRows(rows, pgx.RowToStructByName[{{t.Name}}])
                }
                """);
            var route = "/v1/" + Kebab(Plural(t.Name));
            yield return ($"internal/{pkg}/handler.go", $$"""
                package {{pkg}}

                import (
                	"encoding/json"
                	"errors"
                	"net/http"

                	"github.com/go-chi/chi/v5"
                )

                // Routes registers the {{Words(t.Name)}} endpoints under {{route}}.
                func Routes(r chi.Router, store *Store) {
                	r.Get("{{route}}", func(w http.ResponseWriter, req *http.Request) {
                		items, err := store.List(req.Context(), 100)
                		if err != nil {
                			http.Error(w, "could not list {{Words(Plural(t.Name))}}", http.StatusInternalServerError)
                			return
                		}
                		writeJSON(w, items)
                	})
                	r.Get("{{route}}/{id}", func(w http.ResponseWriter, req *http.Request) {
                		item, err := store.Get(req.Context(), chi.URLParam(req, "id"))
                		if errors.Is(err, ErrNotFound) {
                			http.NotFound(w, req)
                			return
                		}
                		if err != nil {
                			http.Error(w, "could not load {{Words(t.Name)}}", http.StatusInternalServerError)
                			return
                		}
                		writeJSON(w, item)
                	})
                }

                func writeJSON(w http.ResponseWriter, v any) {
                	w.Header().Set("Content-Type", "application/json")
                	_ = json.NewEncoder(w).Encode(v)
                }
                """);
            yield return ($"migrations/{migration++:000}_create_{Table(t)}.sql", SqlTable("fleet", t));
        }
    }

    // ---------------------------------------------------------------- Python pipeline

    private static IEnumerable<(string, string)> Python(DemoProject p)
    {
        yield return ("pyproject.toml", """
            [project]
            name = "analytics-pipeline"
            version = "3.4.0"
            requires-python = ">=3.12"
            dependencies = ["duckdb>=1.1", "pyarrow>=17", "pydantic>=2.9", "structlog>=24.4"]

            [project.optional-dependencies]
            dev = ["pytest>=8.3", "ruff>=0.7"]
            """);
        yield return ("pipeline/__init__.py", "\"\"\"Batch jobs that load the reporting warehouse.\"\"\"\n");
        yield return ("pipeline/runner.py", $$""""
            """Runs the daily jobs in dependency order and records each run in the job log."""
            from __future__ import annotations

            import datetime as dt

            import structlog

            {{string.Join("\n", p.Types.Select(t => $"from pipeline.jobs.{t.Name}_job import load_{t.Name}"))}}

            log = structlog.get_logger()

            JOBS = [
            {{string.Join("\n", p.Types.Select(t => $"    load_{t.Name},"))}}
            ]


            def run_daily(run_date: dt.date) -> None:
                for job in JOBS:
                    started = dt.datetime.now(dt.UTC)
                    rows = job(run_date)
                    log.info("job finished", job=job.__name__, rows=rows, seconds=(dt.datetime.now(dt.UTC) - started).total_seconds())
            """");
        foreach (var t in p.Types)
        {
            var ts = t.Fields.FirstOrDefault(f => f.Type is "datetime" or "date")?.Name ?? "loaded_at";
            yield return ($"pipeline/jobs/{t.Name}_job.py", $$""""
                """Loads {{t.Name}}: {{t.Purpose.ToLowerInvariant()}}."""
                from __future__ import annotations

                import datetime as dt

                from pipeline.warehouse import connect, read_model


                def load_{{t.Name}}(run_date: dt.date) -> int:
                    """Rebuilds the partition of run_date; returns the number of rows written."""
                    sql = read_model("{{t.Name}}")
                    with connect() as con:
                        con.execute("delete from analytics.{{t.Name}} where cast({{ts}} as date) = ?", [run_date])
                        con.execute(f"insert into analytics.{{t.Name}} {sql}", [run_date])
                        return con.execute("select count(*) from analytics.{{t.Name}} where cast({{ts}} as date) = ?", [run_date]).fetchone()[0]
                """");
            var refs = t.Fields.Where(f => f.IsRef).ToList();
            yield return ($"models/{t.Name}.sql", $"""
                -- {t.Purpose}. Partition: {ts}.
                select
                {string.Join(",\n", t.Fields.Select(f => $"    src.{f.Name}"))}
                from raw.{t.Name} as src
                {string.Join("\n", refs.Select(r => $"join analytics.{r.RefTarget} using ({r.Name})"))}
                where cast(src.{ts} as date) = ?
                """);
            yield return ($"tests/test_{t.Name}_job.py", $$"""
                import datetime as dt

                from pipeline.jobs.{{t.Name}}_job import load_{{t.Name}}


                def test_load_{{t.Name}}_is_idempotent(warehouse):
                    day = dt.date(2026, 3, 2)
                    first = load_{{t.Name}}(day)
                    second = load_{{t.Name}}(day)
                    assert first == second
                """);
        }
        yield return ("models/schema.yml", "version: 2\nmodels:\n" + string.Concat(p.Types.Select(t =>
            $"  - name: {t.Name}\n    description: {t.Purpose}.\n    columns:\n" +
            string.Concat(t.Fields.Select(f => $"      - name: {f.Name}\n" + (f.Type == "id" ? "        tests: [unique, not_null]\n" : ""))))));
    }

    // ---------------------------------------------------------------- Component library

    private static IEnumerable<(string, string)> Components(DemoProject p)
    {
        yield return ("package.json", """
            {
              "name": "@acme/design-system",
              "version": "2.8.0",
              "type": "module",
              "exports": { ".": "./dist/index.js", "./tokens.css": "./dist/tokens.css" },
              "peerDependencies": { "react": "^19.0.0" },
              "scripts": { "build": "tsup src/index.ts --dts", "storybook": "storybook dev -p 6006", "test": "vitest" }
            }
            """);
        yield return ("src/index.ts", string.Join("\n", p.Types.Select(t => $"export {{ {t.Name}, type {t.Name}Props }} from \"./components/{t.Name}/{t.Name}\";")) + "\n");
        foreach (var t in p.Types)
        {
            var props = t.Fields.Select(f => $"  /** {Title(Words(f.Name))}. */\n  {f.Name}?: {TsType(f)};");
            var cls = Kebab(t.Name);
            yield return ($"src/components/{t.Name}/{t.Name}.tsx", $$"""
                import { forwardRef, type HTMLAttributes, type ReactNode } from "react";
                import { cx } from "../../utils/cx";
                import "./{{t.Name}}.css";

                export interface {{t.Name}}Props extends HTMLAttributes<HTMLElement> {
                {{string.Join("\n", props)}}
                  children?: ReactNode;
                }

                /** {{t.Purpose}}. See docs/components/{{cls}}.md for usage guidelines. */
                export const {{t.Name}} = forwardRef<HTMLElement, {{t.Name}}Props>(function {{t.Name}}(
                  { {{string.Join(", ", t.Fields.Select(f => f.Name))}}, className, children, ...rest },
                  ref,
                ) {
                  return (
                    <div ref={ref as never} className={cx("ds-{{cls}}", className)} {{string.Join(" ", t.Fields.Where(f => f.IsEnum).Select(f => $"data-{Kebab(f.Name)}={{{f.Name}}}"))}} {...rest}>
                      {children}
                    </div>
                  );
                });
                """);
            yield return ($"src/components/{t.Name}/{t.Name}.stories.tsx", $$"""
                import type { Meta, StoryObj } from "@storybook/react";
                import { {{t.Name}} } from "./{{t.Name}}";

                const meta: Meta<typeof {{t.Name}}> = { title: "Components/{{t.Name}}", component: {{t.Name}} };
                export default meta;

                export const Default: StoryObj<typeof {{t.Name}}> = { args: { children: "{{Title(Words(t.Name))}}" } };
                """);
            yield return ($"src/components/{t.Name}/{t.Name}.css", $$"""
                .ds-{{cls}} {
                  font: var(--ds-font-body);
                  color: var(--ds-color-text);
                  border-radius: var(--ds-radius-md);
                }

                .ds-{{cls}}:focus-visible {
                  outline: 2px solid var(--ds-color-focus);
                  outline-offset: 2px;
                }
                """);
            yield return ($"docs/components/{cls}.md", $$"""
                # {{Title(Words(t.Name))}}

                {{t.Purpose}}.

                ## Props

                | Prop | Type | Description |
                |---|---|---|
                {{string.Join("\n", t.Fields.Select(f => $"| `{f.Name}` | `{TsType(f).Replace("|", "\\|")}` | {Title(Words(f.Name))} |"))}}

                ## Accessibility

                - Keyboard: every interactive part is reachable with Tab and shows the focus ring (`--ds-color-focus`).
                - Contrast: text and boundaries meet WCAG 2.2 AA in the light and the dark theme.
                """);
        }
    }

    // ---------------------------------------------------------------- Flutter app

    private static string DartType(DemoType owner, DemoField f) => f.Type switch
    {
        "decimal" => "double",
        "int" => "int",
        "bool" => "bool",
        "datetime" or "date" => "DateTime",
        _ when f.IsEnum => owner.Name + Pascal(f.Name),
        _ => "String",
    };

    private static IEnumerable<(string, string)> Flutter(DemoProject p)
    {
        yield return ("pubspec.yaml", """
            name: mobile_banking
            description: Accounts, transfers, cards and budgets.
            version: 4.2.0+412
            environment:
              sdk: ">=3.5.0 <4.0.0"
            dependencies:
              flutter:
                sdk: flutter
              flutter_riverpod: ^2.6.0
              go_router: ^14.3.0
              http: ^1.2.2
              intl: ^0.19.0
            """);
        yield return ("lib/core/api_client.dart", """
            import 'dart:convert';

            import 'package:http/http.dart' as http;

            /// Calls the banking API with the session token; throws [ApiException] for non-2xx responses.
            class ApiClient {
              ApiClient(this._http, {required this.baseUrl, required this.token});

              final http.Client _http;
              final Uri baseUrl;
              final String Function() token;

              Future<dynamic> getJson(String path) async {
                final response = await _http.get(baseUrl.resolve(path), headers: {'Authorization': 'Bearer ${token()}'});
                if (response.statusCode >= 300) throw ApiException(response.statusCode, response.body);
                return jsonDecode(response.body);
              }
            }

            class ApiException implements Exception {
              ApiException(this.statusCode, this.body);
              final int statusCode;
              final String body;
            }
            """);
        foreach (var t in p.Types)
        {
            var file = Snake(t.Name);
            var plural = Plural(t.Name);
            var enums = t.Fields.Where(f => f.IsEnum).Select(f => $"\nenum {t.Name}{Pascal(f.Name)} {{ {string.Join(", ", f.EnumValues)} }}\n");
            string Parse(DemoField f) => f.Type switch
            {
                "decimal" => $"(json['{f.Name}'] as num).toDouble()",
                "datetime" or "date" => $"DateTime.parse(json['{f.Name}'] as String)",
                _ when f.IsEnum => $"{t.Name}{Pascal(f.Name)}.values.byName(json['{f.Name}'] as String)",
                _ => $"json['{f.Name}'] as {DartType(t, f)}",
            };
            yield return ($"lib/features/{file}/{file}.dart", $$"""
                /// {{t.Purpose}}.
                class {{t.Name}} {
                  const {{t.Name}}({{{string.Join(", ", t.Fields.Select(f => $"required this.{f.Name}"))}}});

                {{string.Join("\n", t.Fields.Select(f => $"  final {DartType(t, f)} {f.Name};"))}}

                  factory {{t.Name}}.fromJson(Map<String, dynamic> json) => {{t.Name}}(
                {{string.Join("\n", t.Fields.Select(f => $"        {f.Name}: {Parse(f)},"))}}
                      );
                }
                {{string.Concat(enums)}}
                """);
            yield return ($"lib/features/{file}/{file}_repository.dart", $$"""
                import '../../core/api_client.dart';
                import '{{file}}.dart';

                /// Loads {{Words(plural)}} from `/v2/{{Kebab(plural)}}`.
                class {{t.Name}}Repository {
                  {{t.Name}}Repository(this._api);

                  final ApiClient _api;

                  Future<List<{{t.Name}}>> fetchAll() async {
                    final json = await _api.getJson('/v2/{{Kebab(plural)}}') as List<dynamic>;
                    return json.map((e) => {{t.Name}}.fromJson(e as Map<String, dynamic>)).toList();
                  }
                }
                """);
            var title = t.Fields.FirstOrDefault(f => f.Type == "string" && f.Name != "id")?.Name ?? "id";
            yield return ($"lib/features/{file}/{file}_screen.dart", $$"""
                import 'package:flutter/material.dart';
                import 'package:flutter_riverpod/flutter_riverpod.dart';

                import '{{file}}.dart';
                import '{{file}}_providers.dart';

                class {{plural}}Screen extends ConsumerWidget {
                  const {{plural}}Screen({super.key});

                  @override
                  Widget build(BuildContext context, WidgetRef ref) {
                    final items = ref.watch({{Camel(plural)}}Provider);
                    return Scaffold(
                      appBar: AppBar(title: const Text('{{Title(Words(plural))}}')),
                      body: items.when(
                        data: (list) => list.isEmpty
                            ? const Center(child: Text('No {{Words(plural)}} yet'))
                            : ListView.separated(
                                itemCount: list.length,
                                separatorBuilder: (_, __) => const Divider(height: 1),
                                itemBuilder: (context, i) => {{t.Name}}Tile(item: list[i]),
                              ),
                        loading: () => const Center(child: CircularProgressIndicator()),
                        error: (error, _) => Center(child: Text('Could not load {{Words(plural)}}')),
                      ),
                    );
                  }
                }

                class {{t.Name}}Tile extends StatelessWidget {
                  const {{t.Name}}Tile({super.key, required this.item});

                  final {{t.Name}} item;

                  @override
                  Widget build(BuildContext context) => ListTile(title: Text(item.{{title}}.toString()));
                }
                """);
            yield return ($"lib/features/{file}/{file}_providers.dart", $$"""
                import 'package:flutter_riverpod/flutter_riverpod.dart';

                import '../../core/providers.dart';
                import '{{file}}.dart';
                import '{{file}}_repository.dart';

                final {{Camel(t.Name)}}RepositoryProvider = Provider((ref) => {{t.Name}}Repository(ref.watch(apiClientProvider)));

                final {{Camel(plural)}}Provider = FutureProvider.autoDispose<List<{{t.Name}}>>(
                  (ref) => ref.watch({{Camel(t.Name)}}RepositoryProvider).fetchAll(),
                );
                """);
        }
    }
}
