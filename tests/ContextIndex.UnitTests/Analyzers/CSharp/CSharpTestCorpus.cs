// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Analyzers.CSharp;
using ContextIndex.Core.Knowledge;
using ContextIndex.Core.Plugins;
using ContextIndex.Core.Projects;

namespace ContextIndex.UnitTests.Analyzers.CSharp;

/// <summary>A small multi-file ASP.NET Core / EF Core / Dapper corpus with known line numbers.</summary>
internal static class CSharpTestCorpus
{
    public const string SourceName = "shop";

    public static readonly (string Path, string Content)[] Files =
    [
        ("src/Orders/IOrderService.cs", """
            namespace MyApp.Orders;

            public interface IOrderService
            {
                Task<Order?> GetAsync(int id, CancellationToken cancellationToken);
            }
            """),
        ("src/Orders/OrderService.cs", """
            namespace MyApp.Orders;

            /// <summary>Coordinates order retrieval.</summary>
            public sealed class OrderService : IOrderService
            {
                private readonly IOrderRepository repository;

                public OrderService(IOrderRepository repository)
                {
                    this.repository = repository;
                }

                public async Task<Order?> GetAsync(int id, CancellationToken cancellationToken)
                {
                    var order = await repository.FindAsync(id, cancellationToken);
                    return order;
                }

                public Order Create(string number) => new Order { Number = number };

                public Order Create(string number, int customerId) => new Order { Number = number, CustomerId = customerId };
            }
            """),
        ("src/Orders/OrderRepository.cs", """
            using System.Data;
            using Dapper;

            namespace MyApp.Orders;

            public interface IOrderRepository
            {
                Task<Order?> FindAsync(int id, CancellationToken cancellationToken);
            }

            public class OrderRepository : IOrderRepository
            {
                private readonly IDbConnection connection;

                public OrderRepository(IDbConnection connection) => this.connection = connection;

                public Task<Order?> FindAsync(int id, CancellationToken cancellationToken) => Task.FromResult<Order?>(null);

                public async Task<IEnumerable<Customer>> CustomersWithOrdersAsync()
                {
                    return await connection.QueryAsync<Customer>(
                        "SELECT c.* FROM dbo.Customers c JOIN dbo.Orders o ON o.CustomerId = c.Id");
                }

                public void Archive(int id)
                {
                    using var command = new Microsoft.Data.SqlClient.SqlCommand($"DELETE FROM [dbo].[Orders] WHERE Id = {id}");
                    command.CommandText = "INSERT INTO archive.Orders (Id) SELECT Id FROM dbo.Orders";
                }
            }
            """),
        ("src/Orders/Order.cs", """
            namespace MyApp.Orders;

            public class Order
            {
                public int Id { get; set; }
                public string Number { get; set; } = "";
                public int CustomerId { get; set; }
            }

            public record Customer(int Id, string Name);

            public class Invoice
            {
                public int Id { get; set; }
            }
            """),
        ("src/Billing/Payment.cs", """
            using System.ComponentModel.DataAnnotations.Schema;

            namespace MyApp.Billing;

            [Table("Payments", Schema = "billing")]
            public class Payment
            {
                public int Id { get; set; }
            }
            """),
        ("src/Data/ShopDbContext.cs", """
            using Microsoft.EntityFrameworkCore;
            using MyApp.Billing;
            using MyApp.Orders;

            namespace MyApp.Data;

            public class ShopDbContext : DbContext
            {
                public DbSet<Order> Orders => Set<Order>();
                public DbSet<Invoice> Invoices { get; set; } = null!;
                public DbSet<Payment> Payments { get; set; } = null!;

                protected override void OnModelCreating(ModelBuilder modelBuilder)
                {
                    modelBuilder.Entity<Order>().ToTable("Orders", "sales");
                }
            }
            """),
        ("src/Web/OrdersController.cs", """
            using Microsoft.AspNetCore.Mvc;
            using MyApp.Orders;

            namespace MyApp.Web;

            [ApiController]
            [Route("api/[controller]")]
            public class OrdersController : ControllerBase
            {
                private readonly IOrderService orders;

                public OrdersController(IOrderService orders) => this.orders = orders;

                [HttpGet("{id}")]
                public async Task<ActionResult<Order>> Get(int id, CancellationToken cancellationToken)
                {
                    var order = await orders.GetAsync(id, cancellationToken);
                    return order is null ? NotFound() : Ok(order);
                }

                [HttpPost]
                public IActionResult Create(Order order) => Ok(order);
            }
            """),
        ("src/Web/Program.cs", """
            using MyApp.Web;

            var builder = WebApplication.CreateBuilder(args);
            var app = builder.Build();
            var orders = app.MapGroup("/api/v2/orders");
            orders.MapGet("/{id:int}", (int id) => CustomerEndpoints.Describe(id));
            app.MapCustomerEndpoints();
            app.Run();
            """),
        ("src/Web/CustomerEndpoints.cs", """
            namespace MyApp.Web;

            public static class CustomerEndpoints
            {
                public static IEndpointRouteBuilder MapCustomerEndpoints(this IEndpointRouteBuilder app)
                {
                    app.MapGroup("/api/customers").MapGet("/{id}", GetCustomer);
                    return app;
                }

                public static IResult GetCustomer(int id) => Results.Ok(Describe(id));

                public static string Describe(int id) => "customer " + id;
            }
            """),
        ("src/Orders/OrderValidator.cs", """
            namespace MyApp.Orders;

            public partial class OrderValidator : IValidator
            {
                public bool Validate(Order order) => HasNumber(order);
            }

            public interface IValidator
            {
                bool Validate(Order order);
            }
            """),
        ("src/Orders/OrderValidator.Rules.cs", """
            namespace MyApp.Orders;

            public partial class OrderValidator
            {
                private static bool HasNumber(Order order) => order.Number.Length > 0;
            }
            """),
        ("src/Legacy/LegacyThing.cs", """
            namespace MyApp.Legacy;

            public class LegacyThing : BaseEntity, IAuditable
            {
            }
            """),
    ];

    public static CorpusContext Context(Certainty certainty = Certainty.Verified) => new()
    {
        ProjectId = "shop",
        SourceName = SourceName,
        SourceKind = SourceKind.Code,
        DocumentKeyFor = path => EntityKey.Document(SourceName, path),
        FactCertainty = certainty,
    };

    public static IReadOnlyList<SourceFile> SourceFiles(params (string Path, string Content)[] files) =>
        files.Select(f => new SourceFile(f.Path, ".cs", f.Content, SourceKind.Code)).ToArray();

    public static Task<IReadOnlyDictionary<string, DocumentAnalysis>> AnalyzeAsync(Certainty certainty = Certainty.Verified,
        CSharpCorpusAnalyzer? analyzer = null, (string Path, string Content)[]? files = null) =>
        (analyzer ?? new CSharpCorpusAnalyzer()).AnalyzeAsync(Context(certainty), SourceFiles(files ?? Files), TestContext.Current.CancellationToken);

    private static readonly Lazy<Task<IReadOnlyDictionary<string, DocumentAnalysis>>> Verified =
        new(() => AnalyzeAsync(Certainty.Verified), LazyThreadSafetyMode.ExecutionAndPublication);

    /// <summary>Shared result of analyzing <see cref="Files"/> with <see cref="Certainty.Verified"/> (computed once).</summary>
    public static Task<IReadOnlyDictionary<string, DocumentAnalysis>> VerifiedResult => Verified.Value;

    public static ExtractedEntity Entity(this DocumentAnalysis analysis, string key)
    {
        var matches = analysis.Entities.Where(e => e.Key == key).ToList();
        Assert.True(matches.Count == 1, $"Expected exactly one entity '{key}', found {matches.Count}. Entities: {string.Join(", ", analysis.Entities.Select(e => e.Key))}");
        return matches[0];
    }

    public static ExtractedRelation Relation(this DocumentAnalysis analysis, string from, string kind, string to)
    {
        var matches = analysis.Relations.Where(r => r.FromKey == from && r.Kind == kind && r.ToKey == to).ToList();
        Assert.True(matches.Count == 1, $"Expected exactly one relation {from} -{kind}-> {to}, found {matches.Count}. Relations:\n"
            + string.Join("\n", analysis.Relations.Select(r => $"  {r.FromKey} -{r.Kind}-> {r.ToKey} [{r.Certainty}] @{r.Line}")));
        return matches[0];
    }

    public static void NoRelation(this DocumentAnalysis analysis, string from, string kind, string to) =>
        Assert.DoesNotContain(analysis.Relations, r => r.FromKey == from && r.Kind == kind && r.ToKey == to);
}
