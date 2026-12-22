// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
// Which image a screenshot shows in each site theme (plain TypeScript without React, so `node --test` runs it: tests/screenshot-themes.test.mjs).

/** A registered capture of one language and theme: its path in the images repository (imageUrl.ts), CSS size and the numbered regions drawn into it. */
export type ScreenshotVariant = {src: string; width: number; height: number; kind?: 'page' | 'detail'; marks?: string[]};

/** What the figure renders: one block per site theme it differs in (`theme` null: the same block for both themes). */
export type ScreenshotBlock = {theme: 'light' | 'dark' | null; variant: ScreenshotVariant | null};

/** Whether the image's numbered regions are exactly the page's (in numbering order). */
export function marksMatch(variant: ScreenshotVariant | null | undefined, regions: string[]): boolean {
  const drawn = variant?.marks ?? [];
  return !!variant && drawn.length === regions.length && drawn.every((region, i) => region === regions[i]);
}

/**
 * The image of each site theme: the light theme shows the light capture; the dark theme shows the dark capture, and the light one only
 * when there is no usable dark capture (not generated yet, not valid, or its marks differ from the page). A theme without a usable image
 * shows the availability notice. When both themes show the same thing, the figure renders it once.
 */
export function screenshotBlocks(
  variants: Record<string, ScreenshotVariant | null | undefined>,
  regions: string[],
): ScreenshotBlock[] {
  const usable = (theme: string) => (marksMatch(variants[theme], regions) ? (variants[theme] as ScreenshotVariant) : null);
  const light = usable('light');
  const dark = usable('dark') ?? light;
  if (dark === light) return [{theme: null, variant: light}];
  return [
    {theme: 'light', variant: light},
    {theme: 'dark', variant: dark},
  ];
}
