// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1
import React, {type ReactNode} from 'react';
import Translate, {translate} from '@docusaurus/Translate';

/**
 * "Made with ♥ in Switzerland" and the Swiss flag: the footer line of the website (contextindex-website: Layout/MainLayout.razor),
 * copied 1:1 with its inline SVG heart and flag. Screen readers read the whole line as one sentence ("Made with love in Switzerland").
 */
export default function MadeInSwitzerland(): ReactNode {
  return (
    <span
      className="made"
      role="img"
      aria-label={translate({
        id: 'ci.site.madeAccessible',
        message: 'Made with love in Switzerland',
        description: 'Accessible name of the footer line "Made with ♥ in Switzerland" (the website\'s MadeAccessible)',
      })}>
      <span>
        <Translate id="ci.site.madeBefore" description='Footer line, the words before the heart: "Made with" ♥ "in Switzerland"'>
          Made with
        </Translate>
      </span>
      <svg
        className="heart"
        viewBox="0 0 24 24"
        width="15"
        height="15"
        stroke="currentColor"
        strokeWidth="2.2"
        strokeLinecap="round"
        strokeLinejoin="round"
        aria-hidden="true">
        <path d="M12 20s-7-4.4-9.2-8.6C1.3 8.5 3 5 6.4 5c2 0 3.3 1.1 4 2.3h3.2C14.3 6.1 15.6 5 17.6 5 21 5 22.7 8.5 21.2 11.4 19 15.6 12 20 12 20z" />
      </svg>
      <span>
        <Translate id="ci.site.madeAfter" description='Footer line, the words after the heart: "Made with" ♥ "in Switzerland"'>
          in Switzerland
        </Translate>
      </span>
      <svg className="flag" viewBox="0 0 32 32" width="16" height="16" aria-hidden="true">
        <path fill="#DA291C" d="M0 0h32v32H0z" />
        <path fill="#fff" d="M13 6h6v7h7v6h-7v7h-6v-7H6v-6h7z" />
      </svg>
    </span>
  );
}
