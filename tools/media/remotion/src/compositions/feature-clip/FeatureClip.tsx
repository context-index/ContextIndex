import React, {useEffect, useState} from 'react';
import {AbsoluteFill, Img, continueRender, delayRender, interpolate, staticFile, useCurrentFrame} from 'remotion';
import {loadFont} from '@remotion/fonts';
import {easeCard, easeInOut, mix, progress} from '../../shared/anim';
import {Backdrop} from '../../shared/components/Backdrop';
import {Mark} from '../../shared/components/Brand';
import {C, FONT} from '../../shared/theme';
import '../../shared/fonts';

/**
 * A short, visual-only feature clip in any UI language: the page's title and subtitle (the product's own strings in that language),
 * then the published documentation screenshots of the feature (dark theme), with a slow camera over the page and a close-up of a panel.
 * Right-to-left languages are laid out right to left. Inputs (tools/media/videos/videos.registry.json, `npm run fetch-inputs`):
 * public/feature-clip/clip.json (strings and image sizes per language) and public/feature-clip/<lang>/*.webp (the screenshots).
 */
export const FEATURE_CLIP_FRAMES = 300;

export type FeatureClipProps = {lang: string};
export const featureClipDefaults: FeatureClipProps = {lang: 'en'};

type Shot = {file: string; width: number; height: number};
type Clip = {title: string; subtitle: string; dir: 'ltr' | 'rtl'; page: Shot; detail: Shot};

const arabic = loadFont({family: 'Noto Sans Arabic', url: staticFile('fonts/noto-sans-arabic.woff2'), weight: '100 900', format: 'woff2'});

const useClip = (lang: string): Clip | null => {
  const [clip, setClip] = useState<Clip | null>(null);
  const [handle] = useState(() => delayRender('feature clip inputs'));
  useEffect(() => {
    Promise.all([fetch(staticFile('clip.json')).then((r) => r.json()), arabic])
      .then(([all]) => {
        setClip((all as Record<string, Clip>)[lang]);
        continueRender(handle);
      })
      .catch((e) => {
        throw e;
      });
  }, [handle, lang]);
  return clip;
};

export const FeatureClip: React.FC<FeatureClipProps> = ({lang}) => {
  const frame = useCurrentFrame();
  const clip = useClip(lang);
  if (!clip) return null;
  const rtl = clip.dir === 'rtl';
  const font = rtl ? `"Noto Sans Arabic", ${FONT.ui}` : FONT.ui;
  const display = rtl ? `"Noto Sans Arabic", ${FONT.display}` : FONT.display;

  // 0-70: the title card; 50-210: the page with a camera from the top down; 190-280: the panel close-up; 280-300: fade out.
  const titleIn = progress(frame, 6, 30, easeCard);
  const titleUp = progress(frame, 48, 34, easeInOut);
  const pageIn = progress(frame, 52, 30, easeCard);
  const pageOut = progress(frame, 192, 24, easeInOut);
  const detailIn = progress(frame, 196, 30, easeCard);
  const fade = interpolate(frame, [280, 300], [1, 0], {extrapolateLeft: 'clamp', extrapolateRight: 'clamp'});

  const viewW = 1180;
  const viewH = 760;
  const scale = viewW / clip.page.width;
  const scrolled = Math.max(0, clip.page.height * scale - viewH);
  const camera = progress(frame, 70, 140, easeInOut);
  const detailScale = Math.min(1180 / clip.detail.width, 640 / clip.detail.height);

  return (
    <AbsoluteFill style={{opacity: fade, direction: clip.dir}}>
      <Backdrop />
      <div
        style={{
          position: 'absolute',
          top: mix(400, 92, titleUp),
          left: 0,
          right: 0,
          display: 'flex',
          flexDirection: 'column',
          alignItems: 'center',
          gap: mix(18, 8, titleUp),
          opacity: titleIn,
          transform: `translateY(${(1 - titleIn) * 24}px)`,
        }}
      >
        <div style={{display: 'flex', alignItems: 'center', gap: 22}}>
          <Mark size={mix(78, 44, titleUp)} />
          <div style={{font: `600 ${mix(84, 46, titleUp)}px ${display}`, color: C.textStrong, letterSpacing: rtl ? 0 : '-0.02em'}}>{clip.title}</div>
        </div>
        <div style={{font: `400 ${mix(30, 22, titleUp)}px ${font}`, color: C.text2, maxWidth: 1300, textAlign: 'center'}}>{clip.subtitle}</div>
      </div>
      <div
        style={{
          position: 'absolute',
          left: (1920 - viewW) / 2,
          top: 262,
          width: viewW,
          height: viewH,
          overflow: 'hidden',
          borderRadius: 20,
          opacity: pageIn * (1 - pageOut),
          transform: `translateY(${(1 - pageIn) * 60}px) scale(${mix(0.96, 1, pageIn) * mix(1, 0.94, pageOut)})`,
          boxShadow: '0 50px 120px rgba(0,0,0,0.55)',
        }}
      >
        <Img src={staticFile(clip.page.file)} style={{width: viewW, transform: `translateY(${-scrolled * camera}px)`}} />
      </div>
      <div
        style={{
          position: 'absolute',
          left: (1920 - clip.detail.width * detailScale) / 2,
          top: 262 + (640 - clip.detail.height * detailScale) / 2,
          width: clip.detail.width * detailScale,
          opacity: detailIn,
          transform: `scale(${mix(0.9, 1.04, progress(frame, 196, 104, easeInOut))})`,
          filter: `drop-shadow(0 40px 90px rgba(0,0,0,0.6))`,
        }}
      >
        <Img src={staticFile(clip.detail.file)} style={{width: '100%'}} />
      </div>
    </AbsoluteFill>
  );
};
