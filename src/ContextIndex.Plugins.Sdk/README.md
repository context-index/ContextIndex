<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 -->
# ContextIndex plugin contracts

This project defines the contracts shared by ContextIndex and its first-party plugins. The host supplies the contract assembly at runtime. For package installation and approval, see [Plugins](../../docs-site/docs/administration/plugins.mdx).

## Conditional deletion in plugin API 1.7

Use `IPluginHost.DataStore.DeleteAsync(key, ifMatch: entry.ETag, cancellationToken: cancellationToken)`
to delete the version returned by a read or write. The host checks the stored version as part of the delete
on SQLite and PostgreSQL. The method returns `true` if it deleted the entry and `false` if it found no
stored entry, including when another writer deleted it first. If a different version exists, the method
throws `PluginDataConflictException` with its `CurrentETag`. Read the entry again before deciding whether
to retry.

ETags are opaque and identify an entry even when a key is deleted and recreated with the same value.
Refresh any cached ETags after upgrading a host from plugin API 1.6. Plugins that rely on atomic
conditional deletion declare `"pluginApiMinorVersion": 7` in their manifest.
