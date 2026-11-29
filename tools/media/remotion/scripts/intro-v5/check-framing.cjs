// Run against the live Studio from any directory. This reads DOM geometry and
// checks the actions and narration in Chromium without capturing or rendering frames.
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');
const root = path.resolve(__dirname, '../../../../..');
const timeline = require('../../src/compositions/intro-v5/timeline.json');

function getChromium() {
  if (process.env.PLAYWRIGHT_MODULE) return require(process.env.PLAYWRIGHT_MODULE).chromium;
  const props = fs.readFileSync(path.join(root, 'Directory.Packages.props'), 'utf8');
  const [, version] = props.match(/Include="Microsoft\.Playwright" Version="([^"]+)"/);
  const packages = process.env.NUGET_PACKAGES || path.join(os.homedir(), '.nuget', 'packages');
  return require(path.join(packages, 'microsoft.playwright', version, '.playwright', 'package')).chromium;
}

async function main() {
  const browser = await getChromium().launch({executablePath: process.env.CHROMIUM_EXECUTABLE});
  try {
    const page = await browser.newPage({viewport: {width: 1600, height: 1000}});
    await page.goto('http://127.0.0.1:38851/IntroV5');
    await page.waitForFunction(() => typeof window.remotion_setFrame === 'function');
    const scene = timeline.scenes.find(s => s.id === 'models');
    const stats = await page.evaluate(async ({from, duration}) => {
      const phases = new Set();
      let minInsidePane = Infinity, minInsideScene = Infinity;
      for (let offset = 0; offset < duration; offset++) {
        window.remotion_setFrame(from + offset, 'IntroV5', 1);
        await new Promise(resolve => requestAnimationFrame(() => requestAnimationFrame(resolve)));
        const card = document.querySelector('[data-testid="runtime-model"]');
        if (!card) throw Error('Missing runtime card at frame ' + (from + offset));
        const scene = card.closest('[data-runtime-scene]').getBoundingClientRect();
        const pane = card.closest('[data-runtime-content]').parentElement;
        const bounds = card.getBoundingClientRect();
        const actions = card.querySelector('[data-runtime-actions]').getBoundingClientRect();
        const scale = scene.width / 1920;
        function margin(inner, outer) {
          return Math.min(inner.left - outer.left, inner.top - outer.top, outer.right - inner.right, outer.bottom - inner.bottom) / scale;
        }
        const inPane = margin(bounds, pane.getBoundingClientRect());
        const inScene = margin(bounds, scene);
        if (inPane < 0 || inScene < 0 || margin(actions, bounds) < 0 || pane.scrollHeight > pane.clientHeight + 1) {
          throw Error('Clipped runtime card at frame ' + (from + offset) + ' (' + card.dataset.state + ')');
        }
        phases.add(card.querySelector('[data-phase]')?.dataset.phase || card.dataset.state);
        minInsidePane = Math.min(minInsidePane, inPane);
        minInsideScene = Math.min(minInsideScene, inScene);
      }
      return {frames: duration, minInsidePane, minInsideScene, phases: [...phases]};
    }, scene);
    assert.deepEqual(stats.phases, ['reading', 'offloading', 'self-test', 'creating-context', 'ready', 'generating']);
    const voice = page.locator('audio[src*="voice.wav"]').first();
    assert.ok((await voice.getAttribute('src')).includes(timeline.voiceSha256));
    console.log(stats);
  } finally {
    await browser.close();
  }
}

main().catch(error => {console.error(error.message); process.exitCode = 1;});
