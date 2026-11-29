// Run with Node from any directory. The checked-in composition and the archived
// voice drive both Studio and the registry's final export.
const {existsSync} = require('node:fs');
const path = require('node:path');
const {RenderInternals} = require('@remotion/renderer');

process.chdir(path.resolve(__dirname, '../..'));
if (!existsSync('public/intro-v5/voice.wav')) {
  console.error('Restore the preview inputs first: npm run fetch-inputs -- intro-v5 (in tools/media/remotion).');
  process.exit(1);
}

// Studio 4.0.546 binds to all interfaces by default and has no hostname CLI option.
// Its port checks and HTTP server both consume this process-local configuration.
const port = 38851;
const bind = RenderInternals.getPortConfig(true);
bind.host = '127.0.0.1';
bind.hostsToTry = [bind.host];
process.argv = [process.execPath, __filename, 'studio', 'src/index.ts', '--public-dir=public/intro-v5',
  `--port=${port}`, '--no-open'];
console.log(`Intro v5 with narration: http://127.0.0.1:${port}/IntroV5`);
require('@remotion/cli').cli().catch(error => {
  console.error(error);
  process.exitCode = 1;
});
