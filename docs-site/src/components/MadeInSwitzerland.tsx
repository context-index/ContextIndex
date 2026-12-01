// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
import React, {type ReactNode} from 'react';
import Translate, {translate} from '@docusaurus/Translate';
import clsx from 'clsx';

/**
 * The Swiss flag, drawn on the official 32-unit grid: a square red field (#DA291C) with a white cross whose arms are 6 units wide
 * and 7 units long (6 + 6 + 7 + 6 + 7 = 32 across). Inline SVG only: no icon font, no image file.
 */
export function SwissFlag({className}: {className?: string}): ReactNode {
  return (
    <svg className={clsx('ci-swiss-flag', className)} viewBox="0 0 32 32" width="14" height="14" aria-hidden="true" focusable="false">
      <rect width="32" height="32" fill="#DA291C" />
      <rect x="13" y="6" width="6" height="20" fill="#FFFFFF" />
      <rect x="6" y="13" width="20" height="6" fill="#FFFFFF" />
    </svg>
  );
}

/** A heart drawn as inline SVG (two arcs and a point), labelled for screen readers. */
export function Heart({className}: {className?: string}): ReactNode {
  return (
    <svg
      className={clsx('ci-heart', className)}
      viewBox="0 0 24 24"
      width="14"
      height="14"
      role="img"
      aria-label={translate({id: 'ci.madeIn.heart', message: 'love', description: 'Accessible name of the heart in "Made with ♥ in Switzerland"'})}
      focusable="false">
      <path
        fill="currentColor"
        d="M12 21.2 10.6 19.9C5.4 15.2 2 12.1 2 8.3 2 5.2 4.4 2.8 7.5 2.8c1.7 0 3.4.8 4.5 2.1 1.1-1.3 2.8-2.1 4.5-2.1 3.1 0 5.5 2.4 5.5 5.5 0 3.8-3.4 6.9-8.6 11.6L12 21.2Z"
      />
    </svg>
  );
}

/** "Made with ♥ in Switzerland" followed by the Swiss flag; used in the header and the footer. */
export default function MadeInSwitzerland({className}: {className?: string}): ReactNode {
  return (
    <span className={clsx('ci-made-in', className)}>
      <Translate
        id="ci.madeIn"
        description='Header and footer line; {heart} is a heart symbol, keep it in the sentence'
        values={{heart: <Heart />}}>
        {'Made with {heart} in Switzerland'}
      </Translate>
      <SwissFlag />
    </span>
  );
}
