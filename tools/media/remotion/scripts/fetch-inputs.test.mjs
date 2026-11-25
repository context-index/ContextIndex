// node --test scripts/*.test.mjs (npm test): the pure parts of fetch-inputs.mjs.
import assert from 'node:assert/strict';
import {test} from 'node:test';
import {buildClip, parseResx, uiLanguages} from './fetch-inputs.mjs';

test('resource values are read and unescaped', () => {
  const values = parseResx('<root><data name="A" xml:space="preserve"><value>x &amp; y</value></data><data name="B"><value>&lt;b&gt;</value></data></root>');
  assert.deepEqual(values, {A: 'x & y', B: '<b>'});
});

test('the UI languages come from UiLanguages.cs with their direction', () => {
  const source = 'new("en", "English", "us.svg", false),\n new("ar", "العربية", "sy.svg", true),';
  assert.deepEqual(uiLanguages(source), [{code: 'en', dir: 'ltr'}, {code: 'ar', dir: 'rtl'}]);
});

test('the clip has the strings and image sizes of every language, with the neutral fallback', () => {
  const metadata = {'overview/page': {en: {dark: {width: 1100, height: 2500}}, ar: {dark: {width: 1100, height: 2570}}},
    'overview/health': {en: {dark: {width: 968, height: 568}}, ar: {dark: {width: 968, height: 584}}}};
  const resx = {en: {T: 'Overview', S: 'Projects'}, ar: {T: 'نظرة عامة'}};
  const clip = buildClip('strings:T,S;page:overview/page;detail:overview/health', [{code: 'en', dir: 'ltr'}, {code: 'ar', dir: 'rtl'}], resx, metadata);
  assert.equal(clip.ar.title, 'نظرة عامة');
  assert.equal(clip.ar.subtitle, 'Projects');
  assert.equal(clip.ar.dir, 'rtl');
  assert.deepEqual(clip.ar.page, {file: 'ar/overview-page.webp', width: 1100, height: 2570});
  assert.throws(() => buildClip('strings:T,S;page:missing/shot;detail:overview/health', [{code: 'en', dir: 'ltr'}], resx, metadata));
});
