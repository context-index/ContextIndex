import React from 'react';
import {Img, staticFile} from 'remotion';
import {C, FONT} from '../theme';

export const TITLE_BAR = 46;

/** Browser window as on the documentation images: title bar with the address, one hairline, a soft deep shadow. */
export const Window: React.FC<{
  width: number;
  height: number;
  url: string;
  glow?: number;
  style?: React.CSSProperties;
  children: React.ReactNode;
}> = ({width, height, url, glow = 0, style, children}) => (
  <div
    style={{
      position: 'absolute',
      width,
      height,
      borderRadius: 18,
      overflow: 'hidden',
      background: C.surface,
      border: `1px solid ${C.borderStrong}`,
      boxShadow: `0 60px 140px rgba(0,0,0,0.65), 0 18px 40px rgba(0,0,0,0.45), 0 0 ${80 * glow}px rgba(94,234,212,${0.18 * glow})`,
      ...style,
    }}
  >
    <div
      style={{
        height: TITLE_BAR,
        display: 'flex',
        alignItems: 'center',
        padding: '0 18px',
        gap: 8,
        background: C.surface2,
        borderBottom: `1px solid ${C.border}`,
        position: 'relative',
      }}
    >
      {[0, 1, 2].map((i) => (
        <span key={i} style={{width: 12, height: 12, borderRadius: 6, background: C.borderStrong}} />
      ))}
      <div
        style={{
          position: 'absolute',
          left: '50%',
          transform: 'translateX(-50%)',
          height: 28,
          minWidth: width * 0.36,
          padding: '0 16px',
          borderRadius: 8,
          background: C.inset,
          border: `1px solid ${C.border}`,
          display: 'flex',
          alignItems: 'center',
          justifyContent: 'center',
          gap: 8,
          color: C.text2,
          font: `500 14px ${FONT.ui}`,
        }}
      >
        <svg width="12" height="12" viewBox="0 0 12 12" fill="none" aria-hidden>
          <rect x="2" y="5.2" width="8" height="5.8" rx="1.4" stroke={C.muted} strokeWidth="1.3" />
          <path d="M4 5.2V3.8a2 2 0 0 1 4 0v1.4" stroke={C.muted} strokeWidth="1.3" />
        </svg>
        {url}
      </div>
    </div>
    <div style={{position: 'relative', width: '100%', height: height - TITLE_BAR, overflow: 'hidden', background: C.bg}}>{children}</div>
  </div>
);

export type Camera = {x: number; y: number; zoom: number};

/**
 * A raw UI capture shown in a viewport. The capture keeps its own pixel coordinates (2 px per CSS px), so overlays
 * (`children`) are placed in capture pixels and move with the camera.
 */
export const Shot: React.FC<{
  src: string;
  w: number;
  h: number;
  viewW: number;
  viewH: number;
  cam: Camera;
  children?: React.ReactNode;
}> = ({src, w, h, viewW, viewH, cam, children}) => {
  const s = (viewW / w) * cam.zoom;
  return (
    <div style={{position: 'absolute', inset: 0, width: viewW, height: viewH, overflow: 'hidden'}}>
      <div
        style={{
          position: 'absolute',
          left: 0,
          top: 0,
          width: w,
          height: h,
          transformOrigin: '0 0',
          transform: `scale(${s}) translate(${-cam.x}px, ${-cam.y}px)`,
        }}
      >
        <Img src={staticFile(src)} style={{width: w, height: h, display: 'block'}} />
        {children}
      </div>
    </div>
  );
};
