import {loadFont} from '@remotion/fonts';
import {staticFile} from 'remotion';

// The product's self-hosted variable fonts (SIL Open Font License 1.1, see public/fonts/OFL-*.txt).
// loadFont() holds the render (delayRender) until each face is ready, so no frame is drawn with a fallback font.
export const fontsReady = Promise.all([
  loadFont({family: 'Space Grotesk', url: staticFile('fonts/space-grotesk-latin.woff2'), weight: '300 700', format: 'woff2'}),
  loadFont({family: 'Inter', url: staticFile('fonts/inter-latin.woff2'), weight: '100 900', format: 'woff2'}),
  loadFont({family: 'JetBrains Mono', url: staticFile('fonts/jetbrains-mono-latin.woff2'), weight: '400 800', format: 'woff2'}),
]);
