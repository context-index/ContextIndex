// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
import React, {type ReactNode} from 'react';
import DefaultNavbarItem from '@theme-original/NavbarItem/DefaultNavbarItem';
import type {Props} from '@theme/NavbarItem/DefaultNavbarItem';
import {useVersionedPath} from '@site/src/components/useDocsVersion';

/**
 * The section items of the documentation (themeConfig.navbar.items, shown in the menu on narrow screens) keep the reader in the
 * version that is open: "User guide" in Next leads to Next, not to the latest release. Items outside /docs stay as they are.
 */
export default function VersionedNavbarItem(props: Props): ReactNode {
  const to = useVersionedPath(props.to);
  return <DefaultNavbarItem {...props} to={to} />;
}
