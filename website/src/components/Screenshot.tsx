import React, {type ReactNode} from 'react';
import useBaseUrl from '@docusaurus/useBaseUrl';
import useDocusaurusContext from '@docusaurus/useDocusaurusContext';
import clsx from 'clsx';
import shots from '@site/src/data/screenshots.json';
import styles from './Screenshot.module.css';

/**
 * A screenshot of the real application in the reader's theme and language.
 *
 * The images and their metadata are produced by the screenshot generator (tools/showcase, `--scenario docs`), which writes
 * static/img/docs/<name>.<lang>.<theme>.png and src/data/screenshots.json (CSS size and the named regions of every variant).
 * Both theme variants are rendered; CSS shows the one that matches the site's colour mode (like @theme/ThemedImage, but each
 * variant keeps its own callout positions). Arabic pages get the Arabic capture when there is one, every other language the
 * English capture.
 *
 * Callouts are a thin outline around a named region and a numbered badge in the frame's margin beside the image, level with the
 * region. Nothing is drawn across the screenshot's text (no connector lines, no badges on the image); the explanation of each
 * number follows the image as a numbered list.
 */

type Box = [number, number, number, number];
type Variant = {src: string; width: number; height: number; boxes?: Record<string, Box>};
type Shot = Record<string, Record<string, Variant>>;

export type Mark = {
  /** Number shown in the badge; matches the numbered list below the image. */
  n: number;
  /** Name of a region recorded by the generator (screenshots.json, `boxes`). */
  region: string;
};

type Props = {
  /** Screenshot name, e.g. "ai-models/model-card". */
  name: string;
  alt: string;
  caption?: ReactNode;
  marks?: Mark[];
  /** Display width in CSS pixels (defaults to the capture's CSS width, limited by the column). */
  width?: number;
  /** Draw a frame around the image (default true). */
  framed?: boolean;
};

const data = shots as unknown as Record<string, Shot>;

type Placed = {mark: Mark; box: Box; side: 'start' | 'end'; badgeY: number};

/**
 * Badges go into the left or the right margin of the frame (the side nearer to the region), level with the top of the region, and
 * move down when they would touch the badge above them in the same margin.
 */
function placeBadges(marks: Mark[], variant: Variant): Placed[] {
  const placed = marks.map(mark => {
    const box = variant.boxes?.[mark.region];
    if (!box) {
      throw new Error(`Screenshot region "${mark.region}" is not recorded; run the screenshot generator.`);
    }
    // Regions that span (almost) the whole width get their badge on the left.
    const center = box[0] + box[2] / 2;
    const side: 'start' | 'end' = center <= variant.width * 0.6 ? 'start' : 'end';
    return {mark, box, side, badgeY: Math.max(11, box[1] + Math.min(12, box[3] / 2))};
  });
  const gap = 30;
  for (const side of ['start', 'end'] as const) {
    let last = -Infinity;
    for (const item of placed.filter(p => p.side === side).sort((a, b) => a.badgeY - b.badgeY)) {
      item.badgeY = Math.max(item.badgeY, last + gap);
      last = item.badgeY;
    }
  }
  return placed;
}

function Variant({variant, theme, alt, marks, width}: {variant: Variant; theme: string; alt: string; marks: Mark[]; width?: number}): ReactNode {
  const src = useBaseUrl(variant.src);
  const style = {maxWidth: `${width ?? variant.width}px`};
  return (
    <span className={clsx(styles.variant, theme === 'dark' ? 'ci-only-dark' : 'ci-only-light')} style={style}>
      <a href={src} target="_blank" rel="noopener" className={styles.link}>
        <img src={src} alt={alt} width={variant.width} height={variant.height} loading="lazy" decoding="async" className={styles.image} />
      </a>
      {placeBadges(marks, variant).map(({mark, box, side, badgeY}) => {
        const [x, y, w, h] = box;
        const pad = 2;
        const pct = (value: number, total: number) => `${(value / total) * 100}%`;
        return (
          <span key={mark.n} aria-hidden="true">
            <span
              className={styles.outline}
              style={{left: pct(x - pad, variant.width), top: pct(y - pad, variant.height), width: pct(w + 2 * pad, variant.width), height: pct(h + 2 * pad, variant.height)}}
            />
            {/* The badge sits in the frame's margin beside the image, level with its region: it never covers the screenshot. */}
            <span
              className={clsx(styles.badge, side === 'start' ? styles.badgeStart : styles.badgeEnd)}
              style={{top: pct(badgeY, variant.height)}}>
              {mark.n}
            </span>
          </span>
        );
      })}
    </span>
  );
}

export default function Screenshot({name, alt, caption, marks = [], width, framed = true}: Props): ReactNode {
  const {i18n} = useDocusaurusContext();
  const shot = data[name];
  if (!shot?.en) {
    throw new Error(`Screenshot "${name}" is missing; run the screenshot generator (tools/showcase --scenario docs).`);
  }
  const language = i18n.currentLocale === 'ar' && shot.ar ? 'ar' : 'en';
  const variants = shot[language];
  const rtl = language === 'ar';
  return (
    <figure className={clsx(styles.figure, framed && styles.framed, marks.length > 0 && styles.marked)}>
      <span className={styles.stage} dir={rtl ? 'rtl' : 'ltr'}>
        {['light', 'dark'].map(theme =>
          variants[theme] ? <Variant key={theme} variant={variants[theme]} theme={theme} alt={alt} marks={marks} width={width} /> : null,
        )}
      </span>
      {caption ? <figcaption className={styles.caption}>{caption}</figcaption> : null}
    </figure>
  );
}
