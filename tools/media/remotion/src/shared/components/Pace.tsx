import React, {createContext, useContext} from 'react';
import {useCurrentFrame} from 'remotion';

/**
 * Time stretch of one scene. The scenes were choreographed for the 20 s cut; the narrated cut plays the same choreography
 * `pace` times slower (pace 1.8: an entrance of 26 frames takes 47). Loops that only breathe or shimmer (caret, B1, B6) keep
 * their real speed: they read the real frame from useCurrentFrame().
 */
const PaceContext = createContext(1);

export const Pace: React.FC<{pace: number; children: React.ReactNode}> = ({pace, children}) => (
  <PaceContext.Provider value={pace}>{children}</PaceContext.Provider>
);

export const usePace = () => useContext(PaceContext);

/** The scene's choreography clock: the frame since the scene started, divided by its pace (fractional). */
export const useSceneFrame = () => useCurrentFrame() / useContext(PaceContext);
