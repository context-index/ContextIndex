// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
using ContextIndex.Core.Indexing;

namespace ContextIndex.Core.Events;

public interface IDomainEvent
{
    DateTimeOffset OccurredAt { get; }
}

public interface IDomainEventHandler<in TEvent> where TEvent : IDomainEvent
{
    Task HandleAsync(TEvent domainEvent, CancellationToken cancellationToken);
}

/// <summary>In-process event publisher. Handler failures are logged and never propagate to the publisher.</summary>
public interface IDomainEventPublisher
{
    Task PublishAsync<TEvent>(TEvent domainEvent, CancellationToken cancellationToken = default) where TEvent : IDomainEvent;
}

public sealed record IndexRunQueued(IndexRun Run) : IDomainEvent { public DateTimeOffset OccurredAt { get; } = DateTimeOffset.UtcNow; }
public sealed record IndexRunStarted(IndexRun Run) : IDomainEvent { public DateTimeOffset OccurredAt { get; } = DateTimeOffset.UtcNow; }
public sealed record IndexRunProgressed(IndexProgress Progress) : IDomainEvent { public DateTimeOffset OccurredAt { get; } = DateTimeOffset.UtcNow; }
public sealed record IndexRunCompleted(IndexRun Run) : IDomainEvent { public DateTimeOffset OccurredAt { get; } = DateTimeOffset.UtcNow; }
public sealed record ProjectChanged(string ProjectId, string Change) : IDomainEvent { public DateTimeOffset OccurredAt { get; } = DateTimeOffset.UtcNow; }
public sealed record SettingsChanged(string Section) : IDomainEvent { public DateTimeOffset OccurredAt { get; } = DateTimeOffset.UtcNow; }
/// <summary>A built-in embedding model was downloaded and verified (its files are in the models directory).</summary>
public sealed record ModelInstalled(string ModelId) : IDomainEvent { public DateTimeOffset OccurredAt { get; } = DateTimeOffset.UtcNow; }
