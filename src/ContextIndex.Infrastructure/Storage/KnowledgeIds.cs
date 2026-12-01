// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
namespace ContextIndex.Infrastructure.Storage;

/// <summary>
/// Knowledge ids (documents, chunks, sections, entities, relations) are unique per database. With one database per
/// project they are made unique across the installation by placing the storage slot in the high bits:
/// <c>id = slot × 2^40 + local id</c>. The shared database is slot 0, so ids of existing installations do not change.
/// Ids stay below 2^53 (slots up to 8191), so they are exact in JavaScript and JSON clients.
/// </summary>
public static class KnowledgeIds
{
    public const int SlotBits = 40;
    public const long LocalMask = (1L << SlotBits) - 1;
    public const int MaxSlot = (1 << 13) - 1;

    public static long Encode(int slot, long localId)
    {
        if (slot == 0) return localId;
        if (localId is < 0 or > LocalMask) throw new InvalidOperationException("A knowledge id exceeds the per-database id range.");
        return ((long)slot << SlotBits) | localId;
    }

    public static int SlotOf(long id) => id < 0 ? -1 : (int)(id >> SlotBits);

    public static long LocalOf(long id) => id & LocalMask;

    public static long? Encode(int slot, long? localId) => localId is { } id ? Encode(slot, id) : null;
}
