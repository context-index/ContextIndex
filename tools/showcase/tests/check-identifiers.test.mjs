// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1

import assert from 'node:assert/strict';
import path from 'node:path';
import test from 'node:test';
import {fileURLToPath} from 'node:url';
import {KINDS, findingsIn, machineKinds, scanCaptures, scanSources, termKinds} from '../scripts/check-identifiers.mjs';

// Put together here, so that the check does not find its own examples in this file.
const hex = '7c1d'.repeat(8);
const uuid = [hex.slice(0, 8), hex.slice(8, 12), hex.slice(12, 16), hex.slice(16, 20), hex.slice(20)].join('-');
const at = (name, domain) => `${name}@${domain}`;
const kindsIn = (text, kinds = KINDS) => findingsIn(text, kinds, 'capture').map(({what, level}) => `${level} ${what}`);

test('a device id is found with and without dashes', () => {
  for (const text of [`uuid:${hex}`, `GPU-${uuid}`, `nvidia:GPU-${uuid}`, `GPUs uuid:${hex} Execution provider`]) {
    assert.deepEqual(kindsIn(text), ['error a hardware id (uuid:, luid:, nvidia: or GPU-)'], text.replace(hex, '…'));
  }
});

test('the neutral placeholders are accepted', () => {
  const zeros = '0'.repeat(32);
  for (const text of [`uuid:${zeros}`, `GPU-${uuid.replace(/[0-9a-f]/g, '0')}`, ['00', '00', '5E', '00', '53', '01'].join(':'), '00:00:00:00:00:00']) {
    assert.deepEqual(kindsIn(text), [], text);
  }
});

test('addresses, home folders, e-mail addresses and keys are errors; a random id is only to look at', () => {
  assert.deepEqual(kindsIn(['A4', 'BB', '6D', '10', '20', '3F'].join('-')), ['error a MAC address']);
  assert.deepEqual(kindsIn(['192', '168', '7', '21'].join('.')), ['error a private network address']);
  assert.deepEqual(kindsIn(['C:', 'Users', 'someone', 'x'].join('\\')), ['error a home folder']);
  assert.deepEqual(kindsIn(at('someone', 'mail.ch')), ['error an e-mail address']);
  assert.deepEqual(kindsIn(`ghp${'_'}${'a1'.repeat(12)}`), ['error a key or token']);
  assert.deepEqual(kindsIn(uuid), ['look a UUID']);
  assert.deepEqual(kindsIn(['pci', '0000', '64', '00.0'].join(':')), ['error a PCI address']);
  assert.deepEqual(kindsIn('pci:0000:00:00.0'), []);
});

test('what the documentation shows on purpose is accepted', () => {
  for (const text of ['http://127.0.0.1:11434', '10.0.0.0/8, 172.16.0.0/12, 192.168.0.0/16', 'ONNX Runtime 1.24.4.0', 'driver 32.0.21036.11002', 'C:\\Users\\Public',
    '/home/contextindex/data', at('sam.lee', 'example.org'), 'concurrent-burgers-01.png', 'net/url@master#URL', 'E:\\ContextIndex\\data', 'GPU acceleration 0']) {
    assert.deepEqual(kindsIn(text), [], text);
  }
});

test('a user name that is an ordinary word counts only in a path or an address', () => {
  const kinds = machineKinds('worker', 'DESKTOP-TEST1');
  for (const text of ['Cloudflare Worker', 'Worker: 3 jobs', 'workers and worker pools']) assert.deepEqual(kindsIn(text, kinds), [], text);
  for (const text of ['D:\\worker\\x', '/srv/worker/x', 'worker@host', '~worker']) assert.deepEqual(kindsIn(text, kinds), ['error the user name of this machine'], text);
  assert.deepEqual(kindsIn('on desktop-test1.', kinds), ['error the name of this machine']);
});

test('a private term is reported by its line, never by its text', () => {
  const kinds = termKinds('# names\nSecret Name\n\nab\n');
  assert.deepEqual(kindsIn('the secret  name of', kinds), ['error private term (line 2)']);
  assert.deepEqual(kindsIn('secret names', kinds), []);
});

test('captures are grouped by screenshot, and captures without text are counted', () => {
  const manifest = {
    'a/b.en.light': {evidence: {texts: [`uuid:${hex}`]}},
    'a/b.ar.dark': {evidence: {texts: [`uuid:${hex}`]}},
    'a/c.en.light': {evidence: {texts: ['fine']}},
    'a/d.en.light': {},
  };
  const {found, read, withoutText} = scanCaptures(manifest, KINDS);
  assert.equal(read, 4);
  assert.equal(withoutText, 1);
  assert.deepEqual(found.map(({place, variants, level}) => [place, variants, level]), [['a/b', ['en.light', 'ar.dark'], 'error']]);
  assert.equal(scanCaptures(manifest, KINDS, 'a/c').found.length, 0);
});

test('the sources of the generator hold no real identifier', () => {
  assert.deepEqual(scanSources(path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..'), KINDS), []);
});
