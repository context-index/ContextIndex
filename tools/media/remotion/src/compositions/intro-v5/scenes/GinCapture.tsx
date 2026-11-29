import React from 'react';
import {Img, staticFile} from 'remotion';

// Pixel coordinates refer to the existing English Dark Mode crops on the media-assets branch.
const widths = {
  'indexing-run': 1780,
  'search-page': 1900,
  'chat-page': 1900,
  'chat-answer': 1228,
  'chat-sources': 1168,
  'explorer-entity': 1900,
};

export type CaptureBox = readonly [x: number, y: number, width: number, height: number];

/** A viewport onto an original capture. The caller places it in the scene at its natural pixel size. */
export const GinCapture: React.FC<{
  shot: keyof typeof widths;
  box: CaptureBox;
  style?: React.CSSProperties;
}> = ({shot, box: [x, y, width, height], style}) => (
  <div style={{position: 'absolute', width, height, overflow: 'hidden', ...style}}>
    <Img src={staticFile(`shots/${shot}.webp`)} alt="" style={{position: 'absolute', width: widths[shot], maxWidth: 'none', left: -x, top: -y}} />
  </div>
);
