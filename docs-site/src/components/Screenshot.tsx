// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
import React, {type ReactNode} from 'react';
import useBaseUrl from '@docusaurus/useBaseUrl';
import useDocusaurusContext from '@docusaurus/useDocusaurusContext';
import clsx from 'clsx';
import Translate from '@docusaurus/Translate';
import {usePluginData} from '@docusaurus/useGlobalData';
import styles from './Screenshot.module.css';

/** Current registered captures with the numbered highlights declared by the page. */
type Variant = {src: string; width: number; height: number; kind?: 'page' | 'detail'; marks?: string[]};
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
  const data = usePluginData('ci-screenshots') as Record<string, Shot>;
  const shot = data[name];
  if (!shot && !pending) {
    throw new Error(`Unknown screenshot "${name}". Register the capture or mark a planned capture pending.`);
  }
  const regions = expectedRegions(name, marks);
  const variants = shot?.[i18n.currentLocale] ?? {};
  const themes = Object.keys(variants);
  if (!themes.length) themes.push('light');

  return (
    <figure className={styles.figure}>
      {themes.map(theme => {
        const variant = variants[theme];
        const drawn = variant?.marks ?? [];
        const mode = themes.length === 1 ? null : theme;
        if (variant && drawn.length === regions.length && drawn.every((region, i) => region === regions[i])) {
          return <Image key={theme} variant={variant} theme={mode} alt={alt} width={width} />;
        }
        return (
          <div key={theme} className={clsx(styles.pending, mode && `ci-only-${mode}`)}>
            <Translate id="docs.screenshot.pending">An updated screenshot is being prepared.</Translate>
          </div>
        );
      })}
      {caption ? <figcaption className={styles.caption}>{caption}</figcaption> : null}
    </figure>
  );
}
