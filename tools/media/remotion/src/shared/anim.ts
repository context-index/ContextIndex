import {Easing, interpolate} from 'remotion';

/** Ease-out used for most entrances (fast start, soft landing). */
export const easeOut = Easing.bezier(0.2, 0.7, 0.3, 1);
/** Symmetric ease for camera moves. */
export const easeInOut = Easing.bezier(0.65, 0, 0.35, 1);
/** The B2 card curve of the motion gallery. */
export const easeCard = Easing.bezier(0.2, 0.8, 0.2, 1);

/** 0 → 1 between frame `start` and `start + duration`, clamped. */
export const progress = (frame: number, start: number, duration: number, easing: (t: number) => number = easeOut) =>
  interpolate(frame, [start, start + duration], [0, 1], {
    extrapolateLeft: 'clamp',
    extrapolateRight: 'clamp',
    easing,
  });

export const mix = (a: number, b: number, t: number) => a + (b - a) * t;
