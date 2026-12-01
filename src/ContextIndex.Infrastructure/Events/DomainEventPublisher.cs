// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
using ContextIndex.Core.Events;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ContextIndex.Infrastructure.Events;

/// <summary>
/// In-process domain events. Handlers run sequentially in a fresh scope; a failing handler is logged and never
/// affects the publisher. The abstraction allows a message broker to be added later without changing modules.
/// </summary>
public sealed class DomainEventPublisher(IServiceScopeFactory scopeFactory, ILogger<DomainEventPublisher> logger) : IDomainEventPublisher
{
    public event Action<IDomainEvent>? Published;

    public async Task PublishAsync<TEvent>(TEvent domainEvent, CancellationToken cancellationToken = default) where TEvent : IDomainEvent
    {
        using var scope = scopeFactory.CreateScope();
        foreach (var handler in scope.ServiceProvider.GetServices<IDomainEventHandler<TEvent>>())
        {
            try
            {
                await handler.HandleAsync(domainEvent, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Domain event handler {Handler} failed for {Event}", handler.GetType().Name, typeof(TEvent).Name);
            }
        }
        try { Published?.Invoke(domainEvent); }
        catch (Exception ex) { logger.LogWarning(ex, "Domain event subscriber failed for {Event}", typeof(TEvent).Name); }
    }
}
