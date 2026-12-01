// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
import React, {type ReactNode} from 'react';
import MadeInSwitzerland from '@site/src/components/MadeInSwitzerland';

/** Footer bottom line: "Made with ♥ in Switzerland" and the copyright from the site configuration. */
export default function FooterCopyright({copyright}: {copyright: string}): ReactNode {
  return (
    <div className="footer__copyright ci-footer-bottom">
      <MadeInSwitzerland />
      <span className="ci-footer-copyright">{copyright}</span>
    </div>
  );
}
