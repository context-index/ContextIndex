// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
import React, {type ReactNode} from 'react';
import useBaseUrl from '@docusaurus/useBaseUrl';
import useDocusaurusContext from '@docusaurus/useDocusaurusContext';
import clsx from 'clsx';
import {usePluginData} from '@docusaurus/useGlobalData';
import styles from './Screenshot.module.css';

/**
 * A screenshot of the real application in the reader's theme and language.
 *
 * The images are finished compositions of the screenshot generator (tools/showcase, `--scenario docs`): the page in a browser window
 * or a component floated on a backdrop, with the numbered highlights drawn in. The generator writes the images to the branch
 * docs-screenshots (img/docs/<name>.<lang>.<theme>.webp; `npm run fetch-screenshots` puts it into docs-site/screenshots) and their CSS size
 * and numbered marks to src/data/screenshots.json, which the plugin ci-screenshots (docusaurus.config.ts) hands to this component as
 * global data: the English entries and those of the page's language. The marks are checked in every language's build. ContextIndex has
 * the light theme only, so most screenshots have a light variant only: it is shown in both colour modes of the site. The screenshots of
 * the Dark Mode plugin's page also have a dark variant: both are rendered and CSS shows the one that matches the site's colour mode (like
 * @theme/ThemedImage). Every page gets the capture in its own language; a language without this screenshot (or without one of its
 * themes) gets the English one. English is required for every screenshot.
 *
 * A production build links the images at the root of the site (customFields.screenshotBaseUrl, docusaurus.config.ts), where they are
 * copied once for all languages; the development server serves them in its own language's base path.
 *
 * `marks` repeats the numbers of the image for the reader of the source: the build fails when they differ from the numbers drawn
 * into the image, so the numbered list below an image always matches it.
 *
 * `pending` marks a screenshot the generator does not make yet (a new screen): until it exists the page shows nothing in its place
 * (a dashed placeholder with the name in the development server) instead of failing the build. Once the generator writes it, the
 * image appears and its marks are checked like any other; then remove `pending`.
 */

type Variant = {src: string; width: number; height: number; kind?: 'page' | 'detail'; marks?: string[]};
type Shot = Record<string, Record<string, Variant>>;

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
  /** Not generated yet: render nothing (a placeholder in development) instead of failing the build. */
  pending?: boolean;
};


function checkMarks(name: string, marks: Mark[], shot: Shot): void {
  const expected = marks
    .slice()
    .sort((a, b) => a.n - b.n)
    .map((mark, index) => {
      if (mark.n !== index + 1) {
        throw new Error(`Screenshot "${name}": the marks must be numbered 1, 2, 3, ... (found ${mark.n} at position ${index + 1}).`);
      }
      return mark.region;
    });
  for (const [language, variants] of Object.entries(shot)) {
    for (const [theme, variant] of Object.entries(variants)) {
      const drawn = variant.marks ?? [];
      if (drawn.join(',') !== expected.join(',')) {
        throw new Error(
          `Screenshot "${name}" (${language}, ${theme}) has the numbers ${drawn.map((r, i) => `${i + 1}=${r}`).join(' ') || '(none)'}, ` +
            `the page declares ${expected.map((r, i) => `${i + 1}=${r}`).join(' ') || '(none)'}. ` +
            'Change the marks of the page or of the generator (tools/showcase/Docs/DocsScenario.cs) and run it again.',
        );
      }
    }
  }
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
  if (!shot?.en && pending) {
    return process.env.NODE_ENV === 'development' ? (
      <figure className={clsx(styles.figure, styles.pending)}>
        <figcaption className={styles.caption}>
          Screenshot pending: <code>{name}</code>
          {marks.length > 0 ? ` (${marks.map(mark => `${mark.n}=${mark.region}`).join(', ')})` : ''}
        </figcaption>
      </figure>
    ) : null;
  }
  if (!shot?.en) {
    throw new Error(`Screenshot "${name}" is missing; run the screenshot generator (tools/showcase --scenario docs).`);
  }
  checkMarks(name, marks, shot);
  // The page's language, else English (per theme: a language may have only one of them).
  const pick = (theme: string): Variant | undefined => shot[i18n.currentLocale]?.[theme] ?? shot.en[theme];
  const themes = ['light', 'dark'].filter(theme => pick(theme));
  return (
    <figure className={styles.figure}>
      {themes.map(theme => (
        // One theme only (ContextIndex's light theme): the image shows in both colour modes of the site.
        <Image key={theme} variant={pick(theme)!} theme={themes.length > 1 ? theme : null} alt={alt} width={width} />
      ))}
      {caption ? <figcaption className={styles.caption}>{caption}</figcaption> : null}
    </figure>
  );
}
