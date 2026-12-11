<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 -->
# ContextIndex.Plugins.Licensing

Helpers for publishers of ContextIndex plugins - built-in .NET cryptography only (ECDSA P-256/P-384, SHA-256, HMAC, HKDF),
no other dependencies:

- **Publisher keys** (`PublisherKeys`): generate key pairs, fingerprints, import/export (PKCS#8 PEM, SubjectPublicKeyInfo).
- **Plugin packages** (`PluginPackageBuilder`, `PluginPackageArchive`, `PackageSigner`): build, validate and sign `.cipkg` packages.
- **Licenses** (`LicenseIssuer`, `LicenseVerifier`): signed license files bound to a plugin and a ContextIndex installation, with
  validity period, grace period, features and optional online refresh.
- **License format 2** (plugin API 1.3): the customer e-mail, plugin bundles, seats, the renewal lineage; seat files
  (`SeatFiles`: activation requests and deactivation receipts signed by the installation, seat certificates signed by the publisher)
  and the license bundle the host hands to plugins (`LicenseBundle`) with the account confirmation.
- **Enforcement** (`LicenseGuard`, `TamperEvidentClock`): verification inside the plugin with the embedded publisher key, a
  monotonic high-water mark against clock rollback, status reporting to the host.

Ship this assembly **with** your plugin (it is loaded into the plugin's own load context); reference the SDK with
`ExcludeAssets="runtime"`. Private keys belong on the publisher's machine only - never in a repository or a package.
No offline protection is unbreakable on a machine the user controls; see docs/LICENSING.md for the threat model.
