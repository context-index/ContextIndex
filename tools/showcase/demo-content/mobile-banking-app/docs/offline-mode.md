<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 -->
# Offline mode

The app caches the last 90 days of transactions and the account list in an encrypted local database. Without a connection it
shows cached data with a "last updated" time; transfers and card actions are disabled and explain why. Biometric sign-in still
works offline because the key never leaves the secure enclave.
