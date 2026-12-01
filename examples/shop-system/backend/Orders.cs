// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Mvc;

namespace Shop.Backend;

[Table("Orders", Schema = "sales")]
public sealed class Order
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public string Status { get; set; } = "New";
    public decimal Total { get; set; }
}

public interface IOrderRepository
{
    Task<Order?> FindAsync(int id);
    Task CloseAsync(int id);
}

/// <summary>Data access for orders (raw SQL against the shared shop database).</summary>
public sealed class OrderRepository : IOrderRepository
{
    public Task<Order?> FindAsync(int id)
    {
        const string sql = "SELECT Id, CustomerId, Status, Total FROM sales.Orders WHERE Id = @id";
        return Query(sql, id);
    }

    public Task CloseAsync(int id)
    {
        const string sql = "UPDATE sales.Orders SET Status = 'Closed' WHERE Id = @id";
        return Execute(sql, id);
    }

    private static Task<Order?> Query(string sql, int id) => Task.FromResult<Order?>(null);
    private static Task Execute(string sql, int id) => Task.CompletedTask;
}

public sealed class OrderService(IOrderRepository repository)
{
    public Task<Order?> GetAsync(int id) => repository.FindAsync(id);
    public Task CloseAsync(int id) => repository.CloseAsync(id);
}

[ApiController]
[Route("api/[controller]")]
public sealed class OrdersController(OrderService service) : ControllerBase
{
    [HttpGet("{id:int}")]
    public async Task<ActionResult<Order>> Get(int id) => await service.GetAsync(id) is { } order ? order : NotFound();

    [HttpPost("{id:int}/close")]
    public async Task<IActionResult> Close(int id)
    {
        await service.CloseAsync(id);
        return NoContent();
    }
}
