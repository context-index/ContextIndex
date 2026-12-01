// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Web.Components.UI;

/// <summary>
/// Cancellation for a component's "only the latest wins" checks (a path typed into a field is validated after a short pause; a newer
/// edit supersedes the running check). <see cref="Begin"/> cancels the running check and hands out a <see cref="Lease"/> for the new
/// one; the check disposes its lease when it ends, and that disposes its token source. <see cref="Dispose"/> (the component leaves)
/// only cancels: a check still in flight keeps a valid, cancelled token instead of one whose source was disposed under it, and no new
/// check starts afterwards.
/// </summary>
public sealed class LatestCheck : IDisposable
{
    private readonly Lock gate = new();
    private CancellationTokenSource? current;
    private bool disposed;

    /// <summary>Cancels the running check and starts a new one, or returns null once the owner is disposed.</summary>
    public Lease? Begin()
    {
        lock (gate)
        {
            if (disposed) return null;
            current?.Cancel();
            current = new CancellationTokenSource();
            return new Lease(this, current);
        }
    }

    private void End(CancellationTokenSource source)
    {
        lock (gate)
        {
            if (ReferenceEquals(current, source)) current = null;
        }
        source.Dispose();
    }

    /// <summary>Cancels the running check; its lease disposes the token source when the check has ended.</summary>
    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            current?.Cancel();
            current = null;
        }
    }

    /// <summary>One check's cancellation. The token stays valid (never disposed) until the lease itself is disposed.</summary>
    public sealed class Lease : IDisposable
    {
        private readonly LatestCheck owner;
        private readonly CancellationTokenSource source;
        private int ended;

        internal Lease(LatestCheck owner, CancellationTokenSource source)
        {
            this.owner = owner;
            this.source = source;
            Token = source.Token;
        }

        /// <summary>Cancelled when a newer check begins or the owner is disposed.</summary>
        public CancellationToken Token { get; }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref ended, 1) == 0) owner.End(source);
        }
    }
}
