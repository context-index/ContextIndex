<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.1 -->
# ContextIndex brand

The ContextIndex mark ("Wrapped Index") is an index wrapped in a frame: three index lines and a dot inside an open rounded frame.
This folder holds the source files of the mark, the lockups and the icons. Use these files as they are; do not redraw, re-colour
or re-proportion them.

## Files

| File | Use |
|---|---|
| `contextindex-mark-dark.svg` | Mark for dark backgrounds |
| `contextindex-mark-light.svg` | Mark for light backgrounds |
| `contextindex-mark-mono.svg` | Single-colour mark (`currentColor`): white on dark, ink `#0A0C10` on white |
| `contextindex-assistant-dark.svg`, `…-light.svg`, `…-mono.svg` | The AI assistant's mark (see [Assistant mark](#assistant-mark)) |
| `contextindex-assistant-small.svg` | Simplified assistant mark for 20 px and below (favicon geometry, sparkle instead of the dot) |
| `favicon.svg` | Simplified mark for 32 px and below (one index line, heavier strokes, on the app-icon background) |
| `app-icon.svg` | App icon: 128 px rounded square (`rx` 30), background `#0F151C`, border `#22304A`, mark scaled 1.375 |
| `contextindex-lockup-horizontal-dark.svg`, `…-light.svg` | Mark + wordmark side by side (README, documentation) |
| `contextindex-lockup-stacked-dark.svg`, `…-light.svg` | Mark above the wordmark (square formats, light backgrounds) |
| `social-preview.png` | 1280 × 640 social preview / Open Graph image (dark background, horizontal lockup and tagline); upload it under the repository's *Settings → Social preview* |
| `contextindex-icon-128.png` | 128 px PNG of the app icon: the icon of the NuGet packages (`PackageIcon`) |
| `support/buymeacoffee-qr.svg`, `support/stripe-qr.svg`, `support/paypal-qr.svg` | QR codes of the donation links in the README's *Support* section: the same encoding as the app's support page (`QrCodes`: error correction M, byte mode, at least version 4), with a white quiet zone of four modules so they scan on dark backgrounds; the PayPal code carries the payload of the bundled `paypal-qr.png`. When a link changes, generate the code again and check it with a QR decoder |

The lockup SVGs contain the wordmark as outlines, so they render the same everywhere without the font.

Generated from these sources and served by the web UI (`src/ContextIndex.Web/wwwroot`): `favicon.svg`, `favicon.ico` (16, 32 and
48 px), `favicon-16x16.png`, `favicon-32x32.png` (from `favicon.svg`), `favicon-48x48.png`, `apple-touch-icon.png` (180 px, on the
icon background), `icon-192.png`, `icon-512.png` (from `app-icon.svg`) and `site.webmanifest`. When a source changes, render the
rasters again at their exact pixel sizes (rasterize the SVG at the target size; do not scale another PNG).

## Colours

| Role | Dark backgrounds | Light backgrounds |
|---|---|---|
| Frame | Mint `#5EEAD4` | Teal `#0E8F7E` |
| Index lines, "Context" | Paper `#E6E8EE` | Ink `#0F1420` |
| Dot | Violet `#A78BFA` | Deep violet `#6D4FD8` |
| "Index" (wordmark accent) | Mint `#5EEAD4` | Teal `#0E8F7E` |
| Tagline | `#A9B1C2` | – |

Ink `#0A0C10` is the darkest brand colour (backgrounds, monochrome mark on white). In the web UI the colours are design tokens
(`--ci-brand-*` in `src/ContextIndex.Web/wwwroot/css/tokens.css`): the themed tokens switch with the UI theme, so the mark is always
the dark variant in the dark theme and the light variant in the light theme.

## Wordmark

"Context" + "Index" as one word, "Index" in the accent colour. Space Grotesk SemiBold (600), letter spacing −0.035em. The font is
self-hosted (`src/ContextIndex.Web/wwwroot/fonts`, SIL Open Font License 1.1); the UI uses no font CDN. The wordmark is always Latin
and never translated or transliterated, also on Arabic (right-to-left) pages, where it keeps its letter spacing.

Tagline: *Project knowledge, ready for your AI agents.*

## Clear space and minimum sizes

- The mark sits on a 64-unit grid with 9 units of built-in clear space on each side. Keep at least a further quarter of the mark's
  height (16 units) free around the mark or a lockup.
- Full mark: larger than 32 px. At 32 px and below, use the simplified mark (`favicon.svg`).
- Wordmark: at least 14 px. Lockups: the wordmark at about 0.55 × the mark height, cap height centred on the mark.

## Do

- Use the dark variant on dark backgrounds and the light variant on light ones; use the mono mark where only one colour is possible.
- Keep the mark upright and unmirrored, also in right-to-left layouts (there, a lockup starts on the right: mark, then wordmark).
- Give the brand an accessible name "ContextIndex"; hide a mark that sits next to the wordmark from assistive technology.

## Don't

- Change the geometry, stroke weights or proportions, or rotate, skew, outline or mirror the mark.
- Re-colour parts, add gradients, shadows or effects, or place the mark on busy images or low-contrast backgrounds.
- Set the wordmark in another font or weight, change its spacing, split it into two words or translate it.
- Use the full mark at 32 px or below, or the simplified favicon mark at large sizes.

## Assistant mark

The AI chat's assistant has its own mark, derived from the brand mark: the same frame and index lines, with the small violet dot replaced
by a four-point sparkle (✦) in the dot's violet (`#A78BFA` on dark, `#6D4FD8` on light backgrounds). The sparkle is centred at x 46,
y 40.5 of the 64-unit grid, 14 units tall and 13 wide (`M46 33.5Q48 38.5 52.5 40.5Q48 42.5 46 47.5Q44 42.5 39.5 40.5Q44 38.5 46 33.5Z`):
slightly right of the dot so its tips keep clear of the second index line's rounded end, and above the frame's lower stroke (y 49–55).
Its arms are wide enough to stay legible at 24–32 px.

| Place | Variant |
|---|---|
| Avatar of every answer (30 px, 26 px on phones) | Full assistant mark on a quiet rounded tile, theme colours (`AssistantMark`) |
| Empty conversation (welcome) | Full assistant mark, 64 px tile |
| Model chip under the chat input (16 px) | Simplified mark (`AssistantMark Simplified`, `contextindex-assistant-small.svg`) |
| "AI chat" navigation entry (17 px) | Line icon `Icons.Assistant` (simplified: frame, one index line and an outlined sparkle in `currentColor`, like the other navigation icons); the full colour mark is too busy at 16–20 px |

While the assistant thinks or writes, the sparkle pulses gently (scale and opacity, 1.6 s); there is no motion under
`prefers-reduced-motion`. The assistant mark is for the assistant only - never use it as the product logo.

## Loading animations

The "no effects on the mark" rule above has one accepted exception: loading states. The motion catalogue of the web UI
([design system](../design-system.md#motion)) animates parts of the mark while something loads or runs - the index lines draw in
(loading), a stroke runs along the frame (busy), the dot breathes (live), orbits the frame (background work) or turns into the
assistant's sparkle (an answer starts), the whole mark builds itself (app start), the frame fills with the share done (progress). The
geometry, stroke weights and colours never change, the mark is never rotated, skewed or mirrored, the simplified geometry is used at
32 px and below, and the reduced-motion versions are still or nearly still. An animated mark always stands for a state and comes with
its words; the static logo (`BrandMark`, `BrandLogo`, the favicon, the lockups) never animates.

## In the product

| Place | Variant |
|---|---|
| Sidebar | Mark (36 px) + wordmark, theme colours (`BrandMark`, `BrandWordmark`); collapsed: mark only, the link keeps its name |
| Sign-in, first-run setup, consent and error pages | Horizontal lockup (`BrandLogo`, mark 40 px), theme colours |
| Browser tab, bookmarks, home screen | `favicon.svg`, `favicon.ico`, `apple-touch-icon.png`, manifest icons |
| README | Horizontal lockups, dark and light (`<picture>` with `prefers-color-scheme`) |
| NuGet packages | `contextindex-icon-128.png` |
| Container image | OCI labels `org.opencontainers.image.title` (ContextIndex) and `.description` (the tagline); OCI has no logo label |

The Blazor components live in `src/ContextIndex.Web/Components/UI` (`BrandMark`, `BrandWordmark`, `BrandLogo`, `AssistantMark`; colour variants
`Auto`, `Dark`, `Light`, `Mono`).
