// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
import React, {useEffect, useRef, useState, type ReactNode} from 'react';
import useDocusaurusContext from '@docusaurus/useDocusaurusContext';
import clsx from 'clsx';
import Translate from '@docusaurus/Translate';
import {usePluginData} from '@docusaurus/useGlobalData';
import styles from './Screenshot.module.css';
import {imageUrl} from './imageUrl';
import {screenshotBlocks, type ScreenshotVariant as Variant} from './screenshotThemes';
import {useDocsVersionName} from './useDocsVersion';

/** Current registered captures (language → theme → capture; null: registered, not available yet) with their numbered highlights. */
type Shot = Record<string, Record<string, Variant | null>>;

/** The screenshots of one version of the documentation and the address their paths are below (docusaurus.config.ts, screenshotsPlugin). */
type VersionScreenshots = {base: string; shots: Record<string, Shot>};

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

function Image({base, name, variant, theme, alt, width}: {base: string; name: string; variant: Variant; theme: string | null; alt: string; width?: number}): ReactNode {
  const [failed, setFailed] = useState(false);
  const image = useRef<HTMLImageElement>(null);
  const src = imageUrl(base, variant.src);
  const onlyInTheme = theme && `ci-only-${theme}`;
  useEffect(() => {
    // An image of the prerendered page can fail before React listens for its error event: load it once more, then onError reports it.
    const element = image.current;
    if (element?.complete && element.naturalWidth === 0) element.src = src;
  }, [src]);
  if (failed) {
    return (
      <div className={clsx(styles.pending, onlyInTheme)} data-screenshot-failed={name}>
        <Translate id="docs.screenshot.failed">The screenshot could not be loaded.</Translate> {alt}
      </div>
    );
  }
  return (
    <a
      href={src}
      target="_blank"
      rel="noopener"
      className={clsx(styles.link, onlyInTheme)}
      style={{maxWidth: `${Math.min(width ?? variant.width, variant.width)}px`}}>
      <img
        ref={image}
        src={src}
        alt={alt}
        width={variant.width}
        height={variant.height}
        loading="lazy"
        decoding="async"
        className={styles.image}
        data-screenshot={name}
        onError={() => setFailed(true)}
      />
    </a>
  );
}

export default function Screenshot({name, alt, caption, marks = [], width, pending = false}: Props): ReactNode {
  const {i18n} = useDocusaurusContext();
  // The captures of the version of the documentation being read: each cut version keeps the ones its pages showed when it was cut.
  const versions = usePluginData('ci-screenshots') as Record<string, VersionScreenshots>;
  const {base, shots} = versions[useDocsVersionName() ?? 'current'] ?? versions.current;
  const shot = shots[name];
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
          <Image key={`${theme ?? 'any'} ${base}${variant.src}`} base={base} name={name} variant={variant} theme={theme} alt={alt} width={width} />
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
