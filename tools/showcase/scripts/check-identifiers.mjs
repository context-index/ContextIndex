#!/usr/bin/env node
// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
// Looks for real identifiers that no documentation screenshot may show (tools/showcase/LESSONS.md, "Privacy and identifiers"):
//
//   node tools/showcase/scripts/check-identifiers.mjs                                    the capture code and everything else in tools/showcase
//   node tools/showcase/scripts/check-identifiers.mjs --captures <work> [--match <text>]  the page texts of the captures in a work folder
//
// --captures reads <work>/docs-captures/manifest.json, which the generator writes: no app, no browser, no OCR, a few seconds. --match keeps
// only the captures whose name contains the text ("plugins/acceleration", ".ar."). Run it on the pilot and on every batch.
//
// CONTEXTINDEX_PRIVATE_TERMS=<file> adds private names, one per line (# starts a comment): computers, users, projects, hardware that must not
// be shown. Keep that file out of every repository. The user and the computer name of this machine are always looked for in the captures.
//
// "error" must not be published: exit code 1. "look" is often harmless (a random id of the demo installation): open one picture.
// A capture's page text can hold more than its picture shows (a closed section, the faded bottom edge), so open the picture before you
// capture anything again. Values are never printed, only their kind and place. A clean result does not replace a look at the pictures.
import {existsSync, readFileSync, readdirSync, statSync} from 'node:fs';
import {hostname, userInfo} from 'node:os';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
import {parseArgs} from 'node:util';

const HEX = '[0-9a-f]';
const UUID = `${HEX}{8}-${HEX}{4}-${HEX}{4}-${HEX}{4}-${HEX}{12}`;
const SOURCE_FILES = /\.(?:cs|csproj|css|html|js|cjs|mjs|json|jsonl|md|py|ps1|sh|sql|txt|yml|yaml)$/i;

/** Only zeros: the neutral placeholder a masked identifier is shown as. */
const isPlaceholder = value => !/[1-9a-f]/i.test(value.replace(/^(?:GPU-|[a-z]+:)/i, ''));

/** The address ranges RFC 7042 (MAC) and RFC 5737 (IPv4) reserve for documentation, and the two stand-in addresses of the demo pages. */
const isExampleMac = value => /^00[:-]00[:-]5e[:-]00[:-]53/i.test(value);
const isExampleAddress = value => /\.0$/.test(value) || ['10.0.0.5', '10.0.0.17'].includes(value);

/** Each kind: the pattern, whether a match is harmless, and how serious it is in the sources and in the captures. */
export const KINDS = [
  // The product prints a device id as "uuid:" and 32 digits WITHOUT dashes; a pattern for dashed UUIDs alone misses it.
  {what: 'a hardware id (uuid:, luid:, nvidia: or GPU-)', pattern: new RegExp(`\\b(?:(?:uuid|luid|nvidia):(?:GPU-)?(?:${UUID}|(?:0x)?${HEX}{8,32})|GPU-${UUID})\\b`, 'gi'), harmless: isPlaceholder, source: 'error', capture: 'error'},
  {what: 'a UUID', pattern: new RegExp(`(?<![\\w:-])${UUID}(?![\\w-])`, 'gi'), harmless: isPlaceholder, source: 'error', capture: 'look'},
  {what: 'a MAC address', pattern: new RegExp(`(?<![0-9a-z:-])(?:${HEX}{2}:){5}${HEX}{2}(?![0-9a-z:-])|(?<![0-9a-z:-])(?:${HEX}{2}-){5}${HEX}{2}(?![0-9a-z:-])`, 'gi'), harmless: value => isPlaceholder(value) || isExampleMac(value), source: 'error', capture: 'error'},
  {what: 'a PCI address', pattern: new RegExp(`\\bpci:${HEX}{4}:${HEX}{2}:${HEX}{2}\\.[0-7]\\b`, 'gi'), harmless: isPlaceholder, source: 'error', capture: 'error'},
  {what: 'a private network address', pattern: /(?<![\d.])(?:10\.\d{1,3}|192\.168|172\.(?:1[6-9]|2\d|3[01]))\.\d{1,3}\.\d{1,3}(?![\d.]*\d)/g, harmless: isExampleAddress, source: 'error', capture: 'error'},
  {what: 'a home folder', pattern: /\b[a-z]:[\\/]+users[\\/]+(?!public\b|[<{$%])[\w.-]+|(?<![\w.])\/(?:home|Users)\/(?!contextindex\b|app\b|user\b|you\b)[a-z][\w.-]*/gi, source: 'error', capture: 'error'},
  {what: 'an e-mail address', pattern: /(?<![\w.+-])[\w.+-]+@(?!(?:[\w-]+\.)*(?:example|invalid|test|localhost)\b)[\w-]+(?:\.[\w-]+)*\.[a-z]{2,}\b/gi, source: 'error', capture: 'error'},
  {what: 'a key or token', pattern: /\b(?:ghp_|github_pat_|hf_|cfut_|sk_live_|rk_live_)[A-Za-z0-9_]{16,}|-----BEGIN [A-Z ]*PRIVATE KEY/g, source: 'error', capture: 'error'},
];

/** The licensor's public name (the licence notice in every file, the licence page), which can contain the user name of the machine. */
const PUBLIC_NAMES = /husam[\s-]+ebish/gi;

const escaped = text => text.replace(/[.*+?^${}()|[\]\\]/g, '\\$&').replace(/\s+/g, '\\s+');

/** Private names as kinds. A finding names the line of the file, never the term. */
export function termKinds(text) {
  return text.split(/\r?\n/).flatMap((line, index) => {
    const term = line.replace(/#.*/, '').trim();
    return term.length < 3 ? [] : [{what: `private term (line ${index + 1})`, pattern: new RegExp(`(?<![\\p{L}\\p{N}])${escaped(term)}(?![\\p{L}\\p{N}])`, 'giu'), source: 'error', capture: 'error'}];
  });
}

/**
 * This machine. The user name counts only beside \ / @ or ~, because it can be an ordinary word ("Worker: 3 jobs"); the computer name
 * counts everywhere.
 */
export function machineKinds(user, machine) {
  const kinds = [];
  if (user.length >= 3) kinds.push({what: 'the user name of this machine', pattern: new RegExp(`[\\\\/@~]${escaped(user)}(?![\\p{L}\\p{N}])|(?<![\\p{L}\\p{N}])${escaped(user)}[\\\\/@~]`, 'giu'), source: 'error', capture: 'error'});
  if (machine.length >= 4) kinds.push({what: 'the name of this machine', pattern: new RegExp(`(?<![\\p{L}\\p{N}])${escaped(machine)}(?![\\p{L}\\p{N}])`, 'giu'), source: 'error', capture: 'error'});
  return kinds;
}

/** The kinds found in a text, as [{what, level}], each once. `place` is "source" or "capture". */
export function findingsIn(text, kinds, place) {
  const open = text.replace(PUBLIC_NAMES, ' ');
  return kinds
    .filter(({pattern, harmless}) => [...open.matchAll(pattern)].some(([value]) => !harmless?.(value)))
    .map(kind => ({what: kind.what, level: kind[place]}));
}

/** Findings of the sources below a folder, as [{place: "file:line", what, level}]. */
export function scanSources(root, kinds) {
  const found = [];
  for (const entry of readdirSync(root, {recursive: true, withFileTypes: true})) {
    const full = path.join(entry.parentPath, entry.name);
    const file = path.relative(root, full).split(path.sep).join('/');
    if (!entry.isFile() || !SOURCE_FILES.test(entry.name) || /(?:^|\/)(?:bin|obj|node_modules)\//.test(file)) continue;
    readFileSync(full, 'utf8').split(/\r?\n/).forEach((line, index) => {
      for (const finding of findingsIn(line, kinds, 'source')) found.push({place: `${file}:${index + 1}`, ...finding});
    });
  }
  return found;
}

/** Findings of the capture manifest, one per screenshot and kind with its variants, as [{place, variants, what, level}]. */
export function scanCaptures(manifest, kinds, match = '') {
  const found = new Map();
  let read = 0;
  let withoutText = 0;
  for (const [name, capture] of Object.entries(manifest)) {
    if (!name.includes(match)) continue;
    read++;
    const texts = capture.evidence?.texts;
    if (!Array.isArray(texts)) {
      withoutText++;
      continue;
    }
    const [place, ...variant] = name.split('.');
    for (const {what, level} of findingsIn(texts.join('\n'), kinds, 'capture')) {
      const key = `${level} ${place} ${what}`;
      if (!found.has(key)) found.set(key, {place, variants: [], what, level});
      found.get(key).variants.push(variant.join('.'));
    }
  }
  return {found: [...found.values()], read, withoutText};
}

function main() {
  const {values} = parseArgs({options: {captures: {type: 'string'}, match: {type: 'string', default: ''}}});
  const terms = process.env.CONTEXTINDEX_PRIVATE_TERMS;
  if (terms && !existsSync(terms)) throw new Error('CONTEXTINDEX_PRIVATE_TERMS names a file that does not exist.');
  const privateTerms = terms ? termKinds(readFileSync(terms, 'utf8')) : [];
  const kinds = [...KINDS, ...privateTerms];
  if (!terms) console.warn('Warning: CONTEXTINDEX_PRIVATE_TERMS is not set: private names are NOT checked.');

  let found;
  if (values.captures) {
    const file = statSync(values.captures).isDirectory() ? path.join(values.captures, 'docs-captures', 'manifest.json') : values.captures;
    const result = scanCaptures(JSON.parse(readFileSync(file, 'utf8')), [...kinds, ...machineKinds(userInfo().username, hostname())], values.match);
    if (result.read === 0) throw new Error('No capture matches: nothing was checked.');
    found = result.found;
    console.log(`${result.read} captures read, ${privateTerms.length} private terms.`);
    if (result.withoutText > 0) console.warn(`Warning: ${result.withoutText} of them have no recorded page text and were NOT checked.`);
  } else {
    if (values.match) throw new Error('--match needs --captures.');
    found = scanSources(path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..'), kinds);
    console.log(`Sources of tools/showcase read, ${privateTerms.length} private terms.`);
  }

  const errors = found.filter(({level}) => level === 'error');
  for (const {place, variants, what, level} of [...errors, ...found.filter(finding => finding.level !== 'error')]) {
    console.log(`${level}: ${place}${variants ? ` (${variants.length} variants, e.g. ${variants[0]})` : ''}: ${what}`);
  }
  console.log(`${errors.length} errors, ${found.length - errors.length} to look at.`);
  if (errors.length > 0) process.exitCode = 1;
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  try {
    main();
  } catch (error) {
    console.error(error.message);
    process.exitCode = 2;
  }
}
