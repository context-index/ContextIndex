import type {CSSProperties} from 'react';
import {mix} from '../../shared/anim';

// Use the left-edge hinge and two entrance directions of the narrated tour. Straighten
// the glass at the reading beat so line numbers and device readings stay legible.
export function browserMotion(enter: number, time: number, read: number, options: {
  fromBelow?: boolean; push?: number; recess?: number;
} = {}): CSSProperties {
  const {fromBelow = false, push = 0, recess = 0} = options;
  const x = (fromBelow ? 0 : 420) * (1 - enter) - 24 * time - 16 * push;
  const y = (fromBelow ? 140 : 30) * (1 - enter) + 8 * push;
  const yaw = mix(-24, -13, enter) + 4 * time + 5 * read;
  const pitch = mix(8, 4, enter) - 1.5 * time - 2 * read;
  return {
    opacity: enter,
    transformOrigin: '0% 50%',
    transform: `translate3d(${x}px, ${y}px, ${-115 * recess}px) rotateY(${yaw}deg) rotateX(${pitch}deg) scale(${1 + 0.075 * push})`,
  };
}
