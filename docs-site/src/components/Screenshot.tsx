// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
import React, {type ReactNode} from 'react';
import useBaseUrl from '@docusaurus/useBaseUrl';
import useDocusaurusContext from '@docusaurus/useDocusaurusContext';
import clsx from 'clsx';
import Translate from '@docusaurus/Translate';
import {usePluginData} from '@docusaurus/useGlobalData';
import styles from './Screenshot.module.css';
import {screenshotBlocks, type ScreenshotVariant as Variant} from './screenshotThemes';
import {useDocsVersionName} from './useDocsVersion';

/** Current registered captures (language → theme → capture; null: registered, not available yet) with their numbered highlights. */
type Shot = Record<string, Record<string, Variant | null>>;

export type Mark = {
  /** Number of the badge in the image; matches the numbered list below the image. */
  n: number;
  /** Name of the marked region (screenshots.json, `marks`). */
  region: string;
};

type Props = {
  /** Screenshot name, e.g. "ai-models/card-idle". */
  name: string;
  alt: string;
  caption?: ReactNode;
  /** The numbered marks drawn into the image, in order (checked against the generator's data). */
  marks?: Mark[];
  /** Largest display width in CSS pixels (defaults to the image's CSS width, limited by the column). */
  width?: number;
  /** Allow a planned capture before it has a registry entry. */
  pending?: boolean;
};


function expectedRegions(name: string, marks: Mark[]): string[] {
  return [...marks].sort((a, b) => a.n - b.n).map((mark, index) => {
    if (mark.n !== index + 1) {
      throw new Error(`Screenshot "${name}": expected mark ${index + 1}, found ${mark.n}.`);
    }
    return mark.region;
  });
}

function Image({variant, theme, alt, width}: {variant: Variant; theme: string | null; alt: string; width?: number}): ReactNode {
  const {siteConfig} = useDocusaurusContext();
  const root = siteConfig.customFields?.screenshotBaseUrl as string | null | undefined;
  const localized = useBaseUrl(variant.src);
  const src = root ? `${root}${variant.src}` : localized;
  return (
    <a
      href={src}
      target="_blank"
      rel="noopener"
      className={clsx(styles.link, theme === null ? null : theme === 'dark' ? 'ci-only-dark' : 'ci-only-light')}
      style={{maxWidth: `${Math.min(width ?? variant.width, variant.width)}px`}}>
      <img src={src} alt={alt} width={variant.width} height={variant.height} loading="lazy" decoding="async" className={styles.image} />
    </a>
  );
}

export default function Screenshot({name, alt, caption, marks = [], width, pending = false}: Props): ReactNode {
  const {i18n} = useDocusaurusContext();
  // The captures of the version of the documentation being read: each cut version keeps the ones its pages showed when it was cut.
  const versions = usePluginData('ci-screenshots') as Record<string, Record<string, Shot>>;
  const data = versions[useDocsVersionName() ?? 'current'] ?? versions.current;
  const shot = data[name];
  if (!shot && !pending) {
    throw new Error(`Unknown screenshot "${name}". Register the capture or mark a planned capture pending.`);
  }
  const regions = expectedRegions(name, marks);
  // The dark capture in the dark site theme, the light one in the light theme; the light capture in both while there is no usable dark one.
  const blocks = screenshotBlocks(shot?.[i18n.currentLocale] ?? {}, regions);

  return (
    <figure className={styles.figure}>
      {blocks.map(({theme, variant}) =>
        variant ? (
          <Image key={theme ?? 'any'} variant={variant} theme={theme} alt={alt} width={width} />
        ) : (
          <div key={theme ?? 'any'} className={clsx(styles.pending, theme && `ci-only-${theme}`)}>
            <Translate id="docs.screenshot.pending">An updated screenshot is being prepared.</Translate>
          </div>
        ),
      )}
      {caption ? <figcaption className={styles.caption}>{caption}</figcaption> : null}
    </figure>
  );
}
