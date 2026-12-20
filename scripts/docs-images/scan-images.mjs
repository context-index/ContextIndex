#!/usr/bin/env node
// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.1. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-CISAL-1.1
// Looks for private data in a folder of documentation screenshots before they are published (docs-site/README.md, "Screenshots"):
//
//   node scripts/docs-images/scan-images.mjs --images <dir> [--terms <file>] [--ocr] [--match <text>] [--text <file>]
//
//   always   only .webp files below img/docs, no metadata in them (EXIF, XMP, unknown parts), no private term in a file name
//   --ocr    also the text in the pictures, read with the OCR of Windows on this PC: the terms, home folders, e-mail addresses, keys
//
// The terms are the user and the computer name of this PC and every line of --terms (names of private projects, customers, other machines;
// # starts a comment). Keep that file out of every repository. A finding names the line of the file, never the term itself.
// --match reads only files whose path contains the text (for example ".en."), --text keeps the recognized text as JSON Lines.
// OCR misreads letters, so similar ones count as equal; a clean result lowers the risk and does not replace a look at the pictures.
import {spawn} from 'node:child_process';
import {createWriteStream, readFileSync, readdirSync} from 'node:fs';
import {hostname, userInfo} from 'node:os';
import path from 'node:path';
import {createInterface} from 'node:readline';
import {fileURLToPath} from 'node:url';
import {parseArgs} from 'node:util';

/** Public names that contain a term: the licensor is named in the license of the product. */
const PUBLIC = [/husam\s+ebish/gi];

/** What is private whoever made the pictures. The reserved example domains are not, also when the OCR misreads a letter of "example". */
const PATTERNS = [
  {what: 'a home folder', pattern: /[a-z]:[\\/]+users[\\/]+(?!public\b|<)[^\s\\/<>]+|\/(?:home|Users)\/(?!<|contextindex\b|app\b|user\b|you\b)[a-z][^\s/<>]*/i},
  {what: 'an e-mail address', pattern: /[\w.+-]+@(?!(?:[\w-]+\.)*(?:example|invalid|test|localhost)\b)(?!(?:[\w-]+\.)*exam\w{2,4}\.(?:com|org|net)\b)[\w-]+(?:\.[\w-]+)*\.[a-z]{2,}/i},
  {what: 'a key or token', pattern: /\b(?:ghp_|github_pat_|hf_|cfut_|sk_live_|rk_live_)[A-Za-z0-9_]{8,}|-----BEGIN [A-Z ]*PRIVATE KEY/},
];

/** One spelling for what the OCR mixes up: case, I/l/1/|, O/0. */
const normalized = text => text.toLowerCase().replace(/[il1|!]/g, 'l').replace(/[o0]/g, 'o');
const squashed = text => normalized(text).replace(/[^\p{L}\p{N}]/gu, '');

/** The terms as [{label, words, squash}]: long ones are also found when the OCR splits them. */
export function readTerms(source, own = []) {
  const lines = source.split(/\r?\n/).map((line, index) => ({label: `term in line ${index + 1}`, text: line.replace(/#.*/, '').trim()}));
  return [...own, ...lines].filter(term => squashed(term.text).length >= 3).map(({label, text}) => ({
    label,
    words: new RegExp(`(?<![\\p{L}\\p{N}])${normalized(text).replace(/[.*+?^${}()|[\]\\]/g, '\\$&').replace(/\s+/g, '\\s+')}(?![\\p{L}\\p{N}])`, 'u'),
    squash: squashed(text).length >= 7 ? squashed(text) : null,
  }));
}

/** What a text gives away: the labels of the terms, and the patterns unless `patterns` is false (file names). */
export function findingsIn(text, terms, patterns = true) {
  const open = PUBLIC.reduce((rest, name) => rest.replace(name, ' '), text);
  const words = normalized(open);
  const squash = squashed(open);
  return [
    ...terms.filter(term => term.words.test(words) || (term.squash && squash.includes(term.squash))).map(term => term.label),
    ...(patterns ? PATTERNS.filter(({pattern}) => pattern.test(open)).map(({what}) => what) : []),
  ];
}

/** The problems of a WebP file itself: not a WebP, or parts beside the picture (metadata can hold paths and names). */
export function webpProblems(bytes) {
  if (bytes.length < 20 || bytes.toString('latin1', 0, 4) !== 'RIFF' || bytes.toString('latin1', 8, 12) !== 'WEBP') return ['not a WebP file'];
  const problems = [];
  const end = 8 + bytes.readUInt32LE(4);
  if (end !== bytes.length) problems.push('data after the end of the picture');
  for (let at = 12; at + 8 <= Math.min(end, bytes.length);) {
    const part = bytes.toString('latin1', at, at + 4);
    if (!['VP8 ', 'VP8L', 'VP8X', 'ALPH', 'ICCP'].includes(part)) problems.push(`holds "${part.trim()}" data beside the picture`);
    const size = bytes.readUInt32LE(at + 4);
    at += 8 + size + (size % 2);
  }
  return problems;
}

/** Recognized text per file, read by ocr-images.ps1 one picture after the other. */
async function* recognize(files) {
  const script = path.join(path.dirname(fileURLToPath(import.meta.url)), 'ocr-images.ps1');
  const child = spawn('powershell.exe', ['-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-File', script], {stdio: ['pipe', 'pipe', 'inherit']});
  const ended = new Promise((resolve, reject) => {
    child.on('error', reject);
    child.on('close', resolve);
  });
  child.stdin.end(files.join('\n') + '\n');
  for await (const line of createInterface({input: child.stdout})) if (line.startsWith('{')) yield JSON.parse(line);
  const code = await ended;
  if (code !== 0) throw new Error(`The OCR stopped with exit code ${code}.`);
}

async function main() {
  const {values} = parseArgs({options: {images: {type: 'string'}, terms: {type: 'string'}, match: {type: 'string', default: ''}, text: {type: 'string'}, ocr: {type: 'boolean', default: false}}});
  if (!values.images) throw new Error('Usage: node scripts/docs-images/scan-images.mjs --images <dir> [--terms <file>] [--ocr] [--match <text>] [--text <file>]');
  const root = path.resolve(values.images);
  const terms = readTerms(values.terms ? readFileSync(values.terms, 'utf8') : '', [
    {label: 'the user name of this PC', text: userInfo().username},
    {label: 'the name of this PC', text: hostname()},
  ]);
  if (!values.terms) console.warn('Warning: no --terms file: only the user and the computer name of this PC are looked for.');

  let findings = 0;
  const report = (file, found) => {
    for (const what of found) console.error(`${file}: ${what}`);
    findings += found.length;
  };
  const pictures = [];
  for (const entry of readdirSync(root, {recursive: true, withFileTypes: true})) {
    if (!entry.isFile()) continue;
    const full = path.join(entry.parentPath, entry.name);
    const file = path.relative(root, full).split(path.sep).join('/');
    if (!/^img\/docs\/.+\.webp$/.test(file)) {
      console.warn(`Not a screenshot, not published: ${file}`);
      continue;
    }
    if (!file.includes(values.match)) continue;
    pictures.push(full);
    report(file, [...findingsIn(file, terms, false), ...webpProblems(readFileSync(full))]);
  }
  console.log(`${pictures.length} files: names and metadata read, ${terms.length} terms.`);

  if (values.ocr) {
    const log = values.text ? createWriteStream(values.text) : null;
    let read = 0;
    for await (const {file, text, error} of recognize(pictures)) {
      const relative = path.relative(root, file).split(path.sep).join('/');
      report(relative, error === undefined ? findingsIn(text, terms) : [`could not be read: ${error}`]);
      log?.write(JSON.stringify({file: relative, text, error}) + '\n');
      if (++read % 500 === 0) console.log(`${read} of ${pictures.length} pictures read.`);
    }
    log?.end();
    if (read !== pictures.length) throw new Error(`The OCR read ${read} of ${pictures.length} pictures.`);
    console.log(`${read} pictures read with OCR.`);
  }
  console.log(findings > 0 ? `${findings} findings: look at these pictures.` : 'Nothing private found.');
  if (findings > 0) process.exitCode = 1;
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  main().catch(error => {
    console.error(error.message);
    process.exitCode = 1;
  });
}
