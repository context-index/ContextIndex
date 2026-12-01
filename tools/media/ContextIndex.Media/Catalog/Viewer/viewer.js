// Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
// Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
// SPDX-FileCopyrightText: 2026 Husam Ebish
// SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
// The media catalog viewer (tools/media/README.md, "Catalog viewer"): a read-only view of media-catalog.sqlite. Everything is
// rendered with DOM methods (text, never HTML), so catalog text cannot inject markup.
(() => {
  'use strict';
  const core = JSON.parse(document.getElementById('core').textContent);
  const MODE = document.body.dataset.mode;
  const { meta, summary, features, assets, links, flags, translations, glossary } = core;
  const STATUS_ORDER = ['valid', 'outdated', 'missing', 'failed', 'needs-regeneration'];
  const LIMIT = 400;

  // ------------------------------------------------------------------ indexes

  const featureById = new Map(features.map((f, i) => [f.id, i]));
  const children = features.map(() => []);
  const roots = [];
  features.forEach((f, i) => (f.p === undefined ? roots : children[f.p]).push(i));
  const byTitle = (a, b) => features[a].title.localeCompare(features[b].title) || features[a].id.localeCompare(features[b].id);
  roots.sort(byTitle);
  children.forEach(list => list.sort(byTitle));
  const assetById = new Map(assets.map((a, i) => [a.id, i]));
  const linksOfFeature = features.map(() => []);
  const linksOfAsset = assets.map(() => []);
  links.forEach(([a, f, relation, origin, rule]) => {
    linksOfFeature[f].push({ a, relation, origin, rule });
    linksOfAsset[a].push({ f, relation, origin, rule });
  });
  const flagsOfFeature = features.map(() => []);
  const flagsOfAsset = assets.map(() => []);
  flags.forEach(([a, f, raised, commit], i) => {
    flagsOfFeature[f].push(i);
    flagsOfAsset[a].push(i);
  });
  const keyIndex = new Map(translations.map((t, i) => [t.key, i]));
  const languages = meta.languages;
  translations.forEach(t => { t.hasSet = new Set(t.has ? t.has.split(',') : []); });
  // A language is expected for a key when the key's resource set has that language at all.
  const setLanguages = new Map();
  translations.forEach(t => {
    const s = t.set || '';
    if (!setLanguages.has(s)) setLanguages.set(s, new Set());
    t.hasSet.forEach(l => setLanguages.get(s).add(l));
  });
  const statusOf = (t, l) => (t.stale && t.stale[l]) ? 'stale' : t.hasSet.has(l) ? 'current' : setLanguages.get(t.set || '').has(l) ? 'missing' : 'n/a';

  // ------------------------------------------------------------------ helpers

  function h(tag, attrs, ...kids) {
    const el = document.createElement(tag);
    if (attrs) for (const [k, v] of Object.entries(attrs)) {
      if (v === null || v === undefined || v === false) continue;
      if (k === 'class') el.className = v;
      else if (k === 'style') el.setAttribute('style', v);
      else if (k.startsWith('on')) el.addEventListener(k.slice(2), v);
      else el.setAttribute(k, v === true ? '' : v);
    }
    append(el, kids);
    return el;
  }
  function append(el, kids) {
    for (const kid of kids.flat(Infinity)) {
      if (kid === null || kid === undefined || kid === false) continue;
      el.append(kid instanceof Node ? kid : document.createTextNode(String(kid)));
    }
    return el;
  }
  const fmt = n => (n ?? 0).toLocaleString('en-US');
  const pct = (a, b) => (b ? Math.round((a / b) * 100) : 0);
  const chip = (text, cls) => h('span', { class: 'chip ' + (cls || 's-' + text) }, text);
  const kindChip = kind => h('span', { class: 'chip kind' }, kind);
  const card = (title, ...kids) => h('section', { class: 'card' }, title ? h('h3', null, title) : null, ...kids);
  const meter = (value, total) => h('div', { class: 'meter', title: `${fmt(value)} of ${fmt(total)}` },
    h('div', { class: 'bar' }, h('span', { style: `width:${pct(value, total)}%` })), h('span', { class: 'pct' }, pct(value, total) + '%'));
  const featureLink = i => h('a', { href: '#features/' + encodeURIComponent(features[i].id) }, features[i].title);
  const assetHref = i => '#assets/' + encodeURIComponent(assets[i].id);
  const keyHref = key => '#translations/' + encodeURIComponent(key);
  const matches = (q, ...texts) => texts.some(t => t && t.toLowerCase().includes(q));
  const placeholderSvg = () => {
    const ns = 'http://www.w3.org/2000/svg';
    const svg = document.createElementNS(ns, 'svg');
    svg.setAttribute('viewBox', '0 0 24 24');
    svg.setAttribute('fill', 'none');
    svg.setAttribute('stroke', 'currentColor');
    svg.setAttribute('stroke-width', '1.6');
    const path = document.createElementNS(ns, 'path');
    path.setAttribute('d', 'M4 5h16v14H4zM4 15l4-4 4 4 3-3 5 5M15 9.5a1.5 1.5 0 1 0 0-.01');
    svg.append(path);
    return svg;
  };
  const placeholder = text => h('div', { class: 'ph' }, placeholderSvg(), text);

  const parts = {};
  function part(name) {
    if (!parts[name]) parts[name] = (async () => {
      const inline = document.getElementById('part-' + name);
      if (inline) return JSON.parse(inline.textContent);
      if (MODE === 'served') {
        const response = await fetch('data/' + name + '.json');
        if (response.ok) return response.json();
      }
      return null;
    })();
    return parts[name];
  }

  const store = {
    get(k) { try { return localStorage.getItem('media-catalog.' + k); } catch { return null; } },
    set(k, v) { try { localStorage.setItem('media-catalog.' + k, v); } catch { /* private window */ } },
  };

  // ------------------------------------------------------------------ theme and image variant

  const themeButton = document.getElementById('theme');
  function applyTheme(mode) {
    if (mode === 'auto') delete document.documentElement.dataset.theme;
    else document.documentElement.dataset.theme = mode;
    themeButton.textContent = mode;
    store.set('theme', mode);
  }
  applyTheme(store.get('theme') || 'auto');
  themeButton.addEventListener('click', () => {
    const next = { auto: 'light', light: 'dark', dark: 'auto' }[themeButton.textContent] || 'auto';
    applyTheme(next);
    rerenderImages();
  });
  const imgLang = document.getElementById('img-lang');
  const imgTheme = document.getElementById('img-theme');
  const screenshotLanguages = ['en', ...languages.filter(l => l !== 'en')];
  screenshotLanguages.forEach(l => imgLang.append(h('option', { value: l }, l)));
  imgLang.value = store.get('imgLang') || 'en';
  imgTheme.value = store.get('imgTheme') || 'auto';
  imgLang.addEventListener('change', () => { store.set('imgLang', imgLang.value); rerenderImages(); });
  imgTheme.addEventListener('change', () => { store.set('imgTheme', imgTheme.value); rerenderImages(); });
  matchMedia('(prefers-color-scheme: dark)').addEventListener('change', rerenderImages);
  function effectiveTheme() {
    if (imgTheme.value !== 'auto') return imgTheme.value;
    const forced = document.documentElement.dataset.theme;
    if (forced) return forced;
    return matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light';
  }
  const preferredVariant = () => imgLang.value + '.' + effectiveTheme();
  function rerenderImages() { if (current.tab === 'features' || current.tab === 'assets') render(); }

  function shot(asset, variantKey, big) {
    const variant = asset.variants.find(v => v.v === variantKey) || asset.variants.find(v => v.v === 'en.light') || asset.variants[0];
    const box = h('div', { class: 'shot' + (big ? ' big' : '') });
    if (asset.type !== 'screenshot') {
      box.append(placeholder(asset.type === 'video' ? 'video' : 'tutorial'));
      return box;
    }
    if (!variant || !variant.file || !meta.images) {
      box.append(placeholder(meta.images ? 'no image file' : 'image not available locally'));
      return box;
    }
    const img = h('img', { src: meta.images + variant.file, alt: `${asset.title || asset.key} (${variant.v})`, loading: 'lazy', decoding: 'async' });
    img.addEventListener('error', () => img.replaceWith(placeholder('image not found: ' + variant.file)));
    box.append(img);
    return box;
  }

  // ------------------------------------------------------------------ header

  document.getElementById('meta').textContent = [
    meta.source || 'media-catalog.sqlite',
    meta.commit ? 'commit ' + meta.commit.slice(0, 12) : null,
    'read ' + meta.generated,
    MODE === 'served' ? 'served locally' : 'static report',
  ].filter(Boolean).join(' · ');

  document.getElementById('global-search').addEventListener('submit', e => {
    e.preventDefault();
    location.hash = 'search/' + encodeURIComponent(document.getElementById('global-q').value.trim());
  });

  // ------------------------------------------------------------------ routing

  const state = {
    features: { q: '', kind: '', cov: '', expanded: new Set() },
    assets: { q: '', type: '', status: '' },
    flags: { q: '' },
    translations: { q: '', filter: '', lang: '' },
  };
  let current = { tab: 'overview', sel: null };
  const main = document.getElementById('main');

  function parseHash() {
    const raw = location.hash.replace(/^#/, '');
    const slash = raw.indexOf('/');
    const tab = (slash < 0 ? raw : raw.slice(0, slash)) || 'overview';
    const sel = slash < 0 ? null : decodeURIComponent(raw.slice(slash + 1)) || null;
    return { tab, sel };
  }
  window.addEventListener('hashchange', () => { current = parseHash(); render(true); });

  function render(navigated) {
    const tab = current.tab === 'search' ? null : current.tab;
    document.querySelectorAll('#tabs a').forEach(a => { if (a.dataset.tab === tab) a.setAttribute('aria-current', 'page'); else a.removeAttribute('aria-current'); });
    const scroll = window.scrollY;
    main.replaceChildren();
    const view = { overview, features: featuresView, assets: assetsView, flags: flagsView, translations: translationsView, search: searchView }[current.tab] || overview;
    view();
    if (navigated) window.scrollTo(0, 0); else window.scrollTo(0, scroll);
  }

  // ------------------------------------------------------------------ overview

  function overview() {
    const s = summary;
    const assetTotal = type => Object.values(s.assets[type] || {}).reduce((a, b) => a + b, 0);
    const needs = type => (s.assets[type] || {})['needs-regeneration'] || 0;
    const changed = (s.featureStates.changed || 0) + (s.featureStates.new || 0);
    const stale = Object.values(s.translations.languages).reduce((a, l) => a + l.stale, 0);
    const missing = Object.values(s.translations.languages).reduce((a, l) => a + l.missing, 0);
    const tile = (label, value, sub, href) => h('a', { class: 'card tile', href }, h('div', { class: 'label' }, label), h('div', { class: 'value' }, fmt(value)), h('div', { class: 'sub' }, sub));
    main.append(h('div', { class: 'stack' },
      h('div', { class: 'grid tiles' },
        tile('Features', s.features, `${fmt(changed)} changed or new since checked`, '#features'),
        tile('Screenshots', assetTotal('screenshot'), `${fmt(needs('screenshot'))} need regeneration`, '#assets'),
        tile('Videos', assetTotal('video'), `${fmt(needs('video'))} need regeneration`, '#assets'),
        tile('Tutorials', assetTotal('tutorial'), `${fmt((s.assets.tutorial || {}).planned || 0)} planned`, '#assets'),
        tile('Open flags', s.flags.open, `on ${fmt(s.flags.assets)} assets, from ${fmt(s.flags.features)} features`, '#flags'),
        tile('UI strings', s.translations.keys, `${fmt(stale)} stale, ${fmt(missing)} missing translations`, '#translations')),
      h('div', { class: 'grid cols-2' }, coverageCard(), statusCard()),
      h('div', { class: 'grid cols-2' }, gapsCard(), translationsCard())));
  }

  function coverageCard() {
    const s = summary;
    const markup = new Set(meta.markupKinds);
    const uiCount = kind => meta.uiIdsScanned && markup.has(kind) ? features.filter(f => f.kind === kind && f.ui).length : null;
    const rows = Object.entries(s.kinds).sort((a, b) => b[1].total - a[1].total).map(([kind, k]) => {
      const ui = uiCount(kind);
      return h('tr', null, h('td', null, h('a', { href: '#features', onclick: go('#features', () => { state.features.kind = kind; state.features.cov = ''; }) }, kind)),
        h('td', { class: 'num' }, fmt(k.total)), h('td', null, meter(k.screenshots, k.total)), h('td', null, meter(k.tutorials, k.total)),
        h('td', null, ui === null ? h('span', { class: 'faint small' }, markup.has(kind) ? 'not scanned' : 'n/a') : meter(ui, k.total)));
    });
    return card('Coverage by kind', h('div', { class: 'table-wrap' }, h('table', null,
      h('thead', null, h('tr', null, h('th', null, 'Kind'), h('th', { class: 'num' }, 'Features'), h('th', null, 'Screenshot'), h('th', null, 'Tutorial'), h('th', null, 'data-ui-id'))),
      h('tbody', null, rows))),
      h('p', { class: 'small muted' }, 'Share of features linked to at least one screenshot or tutorial (directly, see media catalog link), and of the features rendered as markup that carry their data-ui-id.'));
  }

  function statusCard() {
    const blocks = ['screenshot', 'video', 'tutorial'].map(type => {
      const byStatus = summary.assets[type] || {};
      const total = Object.values(byStatus).reduce((a, b) => a + b, 0);
      const variants = summary.variants[type] || {};
      const vtotal = Object.values(variants).reduce((a, b) => a + b, 0);
      const keys = Object.keys(byStatus).sort((a, b) => (STATUS_ORDER.indexOf(a) + 99) % 99 - (STATUS_ORDER.indexOf(b) + 99) % 99);
      return h('div', null,
        h('div', { class: 'title-row' }, h('strong', null, type + 's'), h('span', { class: 'muted small' }, `${fmt(total)} assets` + (vtotal ? `, ${fmt(vtotal)} variants (${Object.entries(variants).map(([k, v]) => `${fmt(v)} ${k}`).join(', ')})` : ''))),
        h('div', { class: 'stacked', role: 'img', 'aria-label': keys.map(k => `${byStatus[k]} ${k}`).join(', ') },
          keys.map(k => h('span', { class: 'c-' + (STATUS_ORDER.includes(k) ? k : k === 'planned' ? 'planned' : 'other'), style: `width:${(byStatus[k] / total) * 100}%`, title: `${byStatus[k]} ${k}` }))),
        h('div', { class: 'legend' }, keys.map(k => h('a', { href: '#assets', onclick: go('#assets', () => { state.assets.type = type; state.assets.status = k; }) },
          h('i', { class: 'c-' + (STATUS_ORDER.includes(k) ? k : k === 'planned' ? 'planned' : 'other') }), `${fmt(byStatus[k])} ${k}`))));
    });
    return card('Asset status', h('div', { class: 'stack' }, blocks),
      h('p', { class: 'small muted' }, 'An asset needs regeneration while it has an open flag (a feature it shows or explains changed); otherwise its status is the worst of its variants.'));
  }

  function gapsCard() {
    const c = summary.coverage;
    const toCoverage = cov => go('#features', () => { state.features.cov = cov; state.features.kind = ''; state.features.q = ''; });
    const row = (label, n, cov, extra) => h('tr', null, h('td', null, h('a', { href: '#features', onclick: toCoverage(cov) }, label)), h('td', { class: 'num' }, fmt(n)), h('td', { class: 'small muted' }, extra || ''));
    return card('Gaps', h('table', null, h('tbody', null,
      row('Features without a screenshot', c.withoutScreenshot, 'no-screenshot'),
      row('Features without a tutorial', c.withoutTutorial, 'no-tutorial'),
      row('Features without a video', c.withoutVideo, 'no-video'),
      row('Features without any asset', c.withoutAny, 'no-asset'),
      c.withoutUiId !== undefined ? row('Markup features without data-ui-id', c.withoutUiId, 'no-ui-id', `of ${fmt(c.markupFeatures)} pages, sections, elements, dialogs and actions`)
        : h('tr', null, h('td', { colspan: 3, class: 'muted small' }, 'data-ui-id not scanned (run the viewer from the repository).')),
      row('Features changed since their last check', (summary.featureStates.changed || 0), 'changed'),
      row('Features with open flags', summary.flags.features, 'flagged'))));
  }

  function translationsCard() {
    const rows = Object.entries(summary.translations.languages).map(([l, x]) => {
      const total = x.current + x.stale + x.missing;
      return h('tr', { class: 'lang-row' }, h('td', null, l), h('td', null, meter(x.current, total)),
        h('td', { class: 'num' }, x.stale ? h('a', { href: '#translations', onclick: go('#translations', () => { state.translations.filter = 'stale'; state.translations.lang = l; }) }, fmt(x.stale)) : '0'),
        h('td', { class: 'num' }, x.missing ? h('a', { href: '#translations', onclick: go('#translations', () => { state.translations.filter = 'missing'; state.translations.lang = l; }) }, fmt(x.missing)) : '0'));
    });
    const g = summary.translations;
    return card('Translations', h('div', { class: 'table-wrap' }, h('table', null,
      h('thead', null, h('tr', null, h('th', null, 'Lang'), h('th', null, 'Current'), h('th', { class: 'num' }, 'Stale'), h('th', { class: 'num' }, 'Missing'))),
      h('tbody', null, rows))),
      h('p', { class: 'small muted' }, `${fmt(g.keys)} keys, ${fmt(g.notes)} translator notes, ${fmt(g.glossaryTerms)} glossary terms` +
        (g.glossaryFindings === null || g.glossaryFindings === undefined ? '' : `, ${fmt(g.glossaryFindings)} glossary findings`) + '.'));
  }

  // ------------------------------------------------------------------ features

  function coverageClass(f) {
    const [s, v, t] = f.cov;
    const n = (s > 0) + (v > 0) + (t > 0);
    return n === 0 ? 'none' : s > 0 && t > 0 ? 'full' : 'some';
  }
  const COVERAGE_FILTERS = {
    '': ['Any coverage', () => true],
    'no-screenshot': ['Without a screenshot', f => f.cov[0] === 0],
    'no-tutorial': ['Without a tutorial', f => f.cov[2] === 0],
    'no-video': ['Without a video', f => f.cov[1] === 0],
    'no-asset': ['Without any asset', f => f.cov[0] + f.cov[1] + f.cov[2] === 0],
    'no-ui-id': ['Markup without data-ui-id', f => meta.markupKinds.includes(f.kind) && f.ui === false],
    'changed': ['Changed since checked', f => f.state === 'changed' || f.state === 'new'],
    'flagged': ['With open flags', (f, i) => flagsOfFeature[i].length > 0],
  };

  function featuresView() {
    const st = state.features;
    const sel = current.sel !== null && featureById.has(current.sel) ? featureById.get(current.sel) : null;
    if (sel !== null) for (let p = features[sel].p; p !== undefined; p = features[p].p) st.expanded.add(p);
    const list = h('div', { class: 'list tree', role: 'tree' });
    const count = h('div', { class: 'count' });
    const q = h('input', { class: 'field', type: 'search', placeholder: 'Filter by title, id, route, description', value: st.q, 'aria-label': 'Filter features' });
    const kind = h('select', { 'aria-label': 'Kind' }, h('option', { value: '' }, 'Every kind'), Object.keys(summary.kinds).sort().map(k => h('option', { value: k }, k)));
    kind.value = st.kind;
    const cov = h('select', { 'aria-label': 'Coverage' }, Object.entries(COVERAGE_FILTERS).map(([k, [label]]) => h('option', { value: k }, label)));
    cov.value = st.cov;
    const fill = () => {
      list.replaceChildren();
      const filtered = st.q || st.kind || st.cov;
      if (!filtered) {
        count.textContent = `${fmt(features.length)} features · ${fmt(roots.length)} top level`;
        const add = (i, depth) => {
          const open = st.expanded.has(i);
          const kids = children[i];
          const twist = h('button', { class: 'twist' + (open ? ' open' : ''), type: 'button', 'aria-label': open ? 'Collapse' : 'Expand', tabindex: -1,
            onclick: e => { e.preventDefault(); e.stopPropagation(); open ? st.expanded.delete(i) : st.expanded.add(i); fill(); } }, kids.length ? '›' : '');
          list.append(featureItem(i, sel, { depth, twist, expanded: kids.length ? open : null }));
          if (open) kids.forEach(k => add(k, depth + 1));
        };
        roots.forEach(i => add(i, 0));
        return;
      }
      const ql = st.q.toLowerCase();
      const test = COVERAGE_FILTERS[st.cov][1];
      const hits = [];
      features.forEach((f, i) => {
        if (st.kind && f.kind !== st.kind) return;
        if (!test(f, i)) return;
        if (ql && !matches(ql, f.id, f.title, f.route, f.desc)) return;
        hits.push(i);
      });
      count.textContent = `${fmt(hits.length)} of ${fmt(features.length)} features`;
      hits.slice(0, LIMIT).forEach(i => list.append(featureItem(i, sel, { showId: true })));
      if (hits.length > LIMIT) list.append(h('div', { class: 'more' }, `${fmt(hits.length - LIMIT)} more: narrow the filter`));
    };
    q.addEventListener('input', () => { st.q = q.value.trim(); fill(); });
    kind.addEventListener('change', () => { st.kind = kind.value; fill(); });
    cov.addEventListener('change', () => { st.cov = cov.value; fill(); });
    fill();
    const detail = h('div', { class: 'detail' });
    if (sel === null) detail.append(card(null, h('div', { class: 'empty' }, 'Select a feature to see its assets, flags, sources and strings.')));
    else featureDetail(sel, detail);
    main.append(h('div', { class: 'split' + (sel !== null ? ' has-sel' : '') },
      h('aside', { class: 'card pane-list' }, h('div', { class: 'filters' }, q, kind, cov), count, list), detail));
    const on = list.querySelector('.item.on');
    if (on) on.scrollIntoView({ block: 'nearest' });
  }

  function featureItem(i, sel, { depth = 0, twist = null, expanded = null, showId = false } = {}) {
    const f = features[i];
    const flagged = flagsOfFeature[i].length > 0;
    return h('a', { class: 'item' + (i === sel ? ' on' : ''), href: '#features/' + encodeURIComponent(f.id), style: `--depth:${depth}`, role: 'treeitem',
      'aria-expanded': expanded === null ? null : String(expanded), 'aria-selected': String(i === sel) },
      twist, h('span', { class: 'dot ' + (flagged ? 'flag' : coverageClass(f)), title: flagged ? 'open flags' : `screenshots ${f.cov[0]}, videos ${f.cov[1]}, tutorials ${f.cov[2]}` }),
      h('span', { class: 't' }, f.title, showId ? h('span', { class: 'id' }, f.id) : null), kindChip(f.kind));
  }

  // A link that sets a filter first: navigates, or renders again when the hash is already there.
  function go(href, mutate) {
    return e => {
      e.preventDefault();
      mutate();
      if (location.hash === href) render(true); else location.hash = href;
    };
  }

  function backLink(tab) { return h('a', { class: 'btn back', href: '#' + tab }, '‹ Back to the list'); }

  function featureDetail(i, root) {
    const f = features[i];
    const crumbs = [];
    for (let p = f.p; p !== undefined; p = features[p].p) crumbs.unshift(featureLink(p));
    const ownLinks = linksOfFeature[i];
    const ofType = type => ownLinks.filter(l => assets[l.a].type === type);
    const head = card(null, h('div', { class: 'detail-head' }, backLink('features'),
      crumbs.length ? h('nav', { class: 'crumbs', 'aria-label': 'Parents' }, crumbs) : null,
      h('div', { class: 'title-row' }, h('h2', null, f.title), kindChip(f.kind), f.state ? chip(f.state) : null, flagsOfFeature[i].length ? chip(`${flagsOfFeature[i].length} flags`, 's-flag') : null),
      h('div', { class: 'idline' }, f.id, f.route ? '  ·  ' + f.route : ''),
      f.desc ? h('p', { class: 'desc' }, f.desc) : null));
    root.append(head);
    const facts = h('div', { class: 'facts' });
    const fact = (label, value) => facts.append(h('div', { class: 'fact' }, h('b', null, label), h('span', null, value)));
    fact('Screenshots', fmt(f.cov[0]));
    fact('Videos', fmt(f.cov[1]));
    fact('Tutorials', fmt(f.cov[2]));
    fact('data-ui-id', !meta.uiIdsScanned ? 'not scanned' : f.ui ? 'in the markup' : meta.markupKinds.includes(f.kind) ? 'missing' : 'not expected');
    fact('Children', fmt(children[i].length));
    root.append(card('Facts', facts));
    if (children[i].length) root.append(card(`Children (${children[i].length})`, h('div', { class: 'pills' },
      children[i].map(k => h('a', { class: 'pill plain', href: '#features/' + encodeURIComponent(features[k].id) }, features[k].title)))));
    const shots = ofType('screenshot');
    root.append(card(`Screenshots (${shots.length})`, shots.length ? h('div', { class: 'thumbs' }, shots.map(l => assetThumb(l.a, l))) : h('p', { class: 'muted' }, 'No screenshot shows this feature.')));
    const others = [...ofType('video'), ...ofType('tutorial')];
    root.append(card(`Videos and tutorials (${others.length})`, others.length ? assetTable(others.map(l => ({ a: l.a, extra: `${l.relation}, ${l.origin}` })))
      : h('p', { class: 'muted' }, 'No video or tutorial shows or explains this feature.')));
    if (flagsOfFeature[i].length) root.append(flagsCard(flagsOfFeature[i], 'asset'));
    const more = h('div', { class: 'stack' }, h('p', { class: 'muted small' }, 'Loading details…'));
    root.append(card('Sources, strings and settings', more));
    part('details').then(details => {
      const d = (details && details[f.id]) || {};
      more.replaceChildren();
      const pills = (label, values, href) => values && values.length ? h('div', null, h('div', { class: 'small muted' }, label),
        h('div', { class: 'pills' }, values.map(v => href && href(v) ? h('a', { class: 'pill', href: href(v) }, v) : h('span', { class: 'pill' }, v)))) : null;
      append(more, [
        d.permission ? h('div', null, h('span', { class: 'small muted' }, 'Permission '), d.permission) : null,
        d.reason ? h('div', null, h('span', { class: 'small muted' }, 'Last check '), `${d.reason}${d.checked ? ' (' + d.checked + ')' : ''}`) : null,
        pills('Source files', d.sources),
        pills('Resource keys', d.resx, k => keyIndex.has(k) ? keyHref(k) : null),
        pills('Settings', d.settings),
        pills('API', d.api),
        pills('CLI', d.cli),
        pills('Related features', d.related, k => featureById.has(k) ? '#features/' + encodeURIComponent(k) : null),
        pills('data-ui-id in', d.uiFiles),
        d.notes ? h('div', null, h('div', { class: 'small muted' }, 'Tutorial notes'), h('p', { class: 'note' }, d.notes)) : null,
      ]);
      if (!more.childElementCount) more.append(h('p', { class: 'muted' }, 'No sources, strings or settings listed.'));
    });
  }

  function assetThumb(a, link) {
    const asset = assets[a];
    return h('a', { class: 'thumb', href: assetHref(a), title: link && link.rule ? `${link.relation} (${link.origin}: ${link.rule})` : asset.id },
      shot(asset, preferredVariant(), false),
      h('div', { class: 'cap' }, h('span', null, asset.key), chip(asset.status)),
      h('div', { class: 'small muted', style: 'overflow:hidden;text-overflow:ellipsis;white-space:nowrap' }, asset.title || ''));
  }

  function assetTable(rows) {
    return h('div', { class: 'table-wrap' }, h('table', null, h('tbody', null, rows.map(({ a, extra }) => {
      const asset = assets[a];
      return h('tr', null, h('td', null, h('a', { href: assetHref(a) }, asset.title || asset.key), h('div', { class: 'idline' }, asset.id)),
        h('td', null, chip(asset.status)), h('td', { class: 'small muted' }, extra || ''));
    }))));
  }

  // ------------------------------------------------------------------ assets

  function assetsView() {
    const st = state.assets;
    const sel = current.sel !== null && assetById.has(current.sel) ? assetById.get(current.sel) : null;
    const list = h('div', { class: 'list' });
    const count = h('div', { class: 'count' });
    const q = h('input', { class: 'field', type: 'search', placeholder: 'Filter by id, title, route', value: st.q, 'aria-label': 'Filter assets' });
    const type = h('select', { 'aria-label': 'Type' }, h('option', { value: '' }, 'Every type'), ['screenshot', 'video', 'tutorial'].map(t => h('option', { value: t }, t)));
    type.value = st.type;
    const statuses = [...new Set(assets.map(a => a.status))].sort();
    const status = h('select', { 'aria-label': 'Status' }, h('option', { value: '' }, 'Every status'), statuses.map(s => h('option', { value: s }, s)));
    status.value = st.status;
    const fill = () => {
      list.replaceChildren();
      const ql = st.q.toLowerCase();
      const hits = [];
      assets.forEach((a, i) => {
        if (st.type && a.type !== st.type) return;
        if (st.status && a.status !== st.status) return;
        if (ql && !matches(ql, a.id, a.title, a.route, a.area)) return;
        hits.push(i);
      });
      count.textContent = `${fmt(hits.length)} of ${fmt(assets.length)} assets`;
      hits.slice(0, LIMIT).forEach(i => list.append(h('a', { class: 'item' + (i === sel ? ' on' : ''), href: assetHref(i) },
        h('span', { class: 't' }, assets[i].title || assets[i].key, h('span', { class: 'id' }, assets[i].id)), chip(assets[i].status))));
      if (hits.length > LIMIT) list.append(h('div', { class: 'more' }, `${fmt(hits.length - LIMIT)} more: narrow the filter`));
    };
    q.addEventListener('input', () => { st.q = q.value.trim(); fill(); });
    type.addEventListener('change', () => { st.type = type.value; fill(); });
    status.addEventListener('change', () => { st.status = status.value; fill(); });
    fill();
    const detail = h('div', { class: 'detail' });
    if (sel === null) {
      const shown = assets.map((a, i) => i).filter(i => assets[i].type === 'screenshot' && (!st.status || assets[i].status === st.status)).slice(0, 48);
      detail.append(card('Screenshots', h('p', { class: 'small muted' }, `The first ${shown.length} screenshots${st.status ? ' with status ' + st.status : ''}; select an asset for its variants, features and flags.`),
        h('div', { class: 'thumbs' }, shown.map(i => assetThumb(i)))));
    } else assetDetail(sel, detail);
    main.append(h('div', { class: 'split' + (sel !== null ? ' has-sel' : '') },
      h('aside', { class: 'card pane-list' }, h('div', { class: 'filters' }, q, type, status), count, list), detail));
    const on = list.querySelector('.item.on');
    if (on) on.scrollIntoView({ block: 'nearest' });
  }

  function assetDetail(a, root) {
    const asset = assets[a];
    let selected = asset.variants.some(v => v.v === preferredVariant()) ? preferredVariant() : (asset.variants[0] || {}).v;
    root.append(card(null, h('div', { class: 'detail-head' }, backLink('assets'),
      h('div', { class: 'title-row' }, h('h2', null, asset.title || asset.key), chip(asset.type, 'kind'), chip(asset.status),
        asset.declared && asset.declared !== asset.status ? h('span', { class: 'small muted' }, 'declared: ' + asset.declared) : null),
      h('div', { class: 'idline' }, asset.id, asset.route ? '  ·  ' + asset.route : ''),
      asset.description ? h('p', { class: 'desc' }, asset.description) : null,
      asset.goal ? h('p', { class: 'desc' }, asset.goal) : null)));

    if (asset.type === 'screenshot') {
      const big = h('div');
      const table = h('div');
      const langs = [...new Set(asset.variants.map(v => v.v.split('.')[0]))];
      const themes = [...new Set(asset.variants.map(v => v.v.split('.')[1]))];
      const matrix = h('div', { class: 'matrix', style: `--cols:${themes.length}` });
      const draw = () => {
        big.replaceChildren(shot(asset, selected, true));
        matrix.replaceChildren();
        append(matrix, [h('span'), themes.map(t => h('span', { class: 'h' }, t))]);
        langs.forEach(l => {
          matrix.append(h('span', { class: 'rowh' }, l));
          themes.forEach(t => {
            const v = asset.variants.find(x => x.v === `${l}.${t}`);
            matrix.append(v ? h('button', { type: 'button', class: `cell s-${v.status}${v.v === selected ? ' on' : ''}`, title: `${v.v}: ${v.status}${v.reason ? ' (' + v.reason + ')' : ''}`,
              onclick: () => { selected = v.v; draw(); } }, v.status) : h('span', { class: 'faint' }, '–'));
          });
        });
        const v = asset.variants.find(x => x.v === selected);
        table.replaceChildren(v ? h('div', { class: 'facts' },
          [['Variant', v.v], ['Status', v.status], ['Reason', v.reason || '–'], ['File', v.file || '–'], ['Generated', v.generated || '–'], ['Commit', v.commit || '–'],
            ['Size', v.w ? `${v.w} × ${v.h} CSS px` : '–'], ['Bytes', v.bytes ? fmt(v.bytes) : '–'], ['Direction', v.dir || '–'], ['Same as', v.same || '–']]
            .map(([k, val]) => h('div', { class: 'fact' }, h('b', null, k), h('span', null, val)))) : null);
      };
      draw();
      root.append(card('Image', big, meta.images ? null : h('p', { class: 'small muted' }, 'Images are on the docs-screenshots branch: serve the viewer with --images <checkout> or --images-ref docs-screenshots.')));
      root.append(card(`Variants (${asset.variants.length})`, h('div', { class: 'table-wrap' }, matrix), h('div', { style: 'margin-top:12px' }, table)));
    } else if (asset.variants.length) {
      root.append(card(`Outputs (${asset.variants.length})`, h('div', { class: 'table-wrap' }, h('table', null,
        h('thead', null, h('tr', null, h('th', null, 'Variant'), h('th', null, 'Status'), h('th', null, 'Reason'), h('th', null, 'File'), h('th', null, 'Generated'))),
        h('tbody', null, asset.variants.map(v => h('tr', null, h('td', null, v.v), h('td', null, chip(v.status)), h('td', { class: 'small' }, v.reason || ''),
          h('td', { class: 'small mono' }, v.file || '', v.location ? h('div', { class: 'faint' }, v.location) : null), h('td', { class: 'small' }, v.generated || ''))))))));
    }
    const facts = [['Area', asset.area], ['Kind', asset.kind], ['Group', asset.group], ['Audience', asset.audience], ['Composition', asset.composition],
      ['Languages', asset.languages && asset.languages.join(', ')], ['Theme', asset.theme], ['Duration', asset.durationSeconds && asset.durationSeconds + ' s']].filter(([, v]) => v);
    if (facts.length) root.append(card('Facts', h('div', { class: 'facts' }, facts.map(([k, v]) => h('div', { class: 'fact' }, h('b', null, k), h('span', null, v))))));
    if (asset.docs && asset.docs.length) root.append(card('Documentation pages', h('div', { class: 'pills' }, asset.docs.map(d => h('span', { class: 'pill' }, d)))));
    if (asset.steps && asset.steps.length) root.append(card('Steps', h('ol', null, asset.steps.map(s => h('li', null, typeof s === 'string' ? s : JSON.stringify(s))))));
    if (asset.notes) root.append(card('Notes', h('p', { class: 'note' }, typeof asset.notes === 'string' ? asset.notes : JSON.stringify(asset.notes))));
    const own = linksOfAsset[a];
    root.append(card(`Features (${own.length})`, own.length ? h('div', { class: 'table-wrap' }, h('table', null, h('tbody', null,
      own.slice(0, LIMIT).map(l => h('tr', null, h('td', null, featureLink(l.f), h('div', { class: 'idline' }, features[l.f].id)), h('td', null, kindChip(features[l.f].kind)),
        h('td', { class: 'small muted' }, `${l.relation}, ${l.origin}${l.rule ? ': ' + l.rule : ''}`))))))
      : h('p', { class: 'muted' }, 'Not linked to any feature.')));
    if (flagsOfAsset[a].length) root.append(flagsCard(flagsOfAsset[a], 'feature'));
  }

  // ------------------------------------------------------------------ flags

  function flagsCard(indexes, show) {
    const body = h('div');
    const title = `Open flags (${indexes.length})`;
    const box = card(title, h('p', { class: 'small muted' }, show === 'asset'
      ? 'Assets flagged because this feature changed (or a feature it is shown in, or a related one). Cleared by media catalog confirm <asset> after regenerating.'
      : 'Features whose change flagged this asset. Regenerate it, check it, then run media catalog confirm ' + '<asset>.'), body);
    part('chains').then(chains => {
      indexes.slice(0, LIMIT).forEach(i => {
        const [a, f, raised, commit] = flags[i];
        body.append(h('details', { class: 'flag' }, h('summary', null,
          show === 'asset' ? h('a', { href: assetHref(a) }, assets[a].id) : featureLink(f),
          show === 'asset' ? chip(assets[a].status) : kindChip(features[f].kind),
          h('span', { class: 'small muted' }, `raised ${raised}${commit ? ' at ' + commit : ''}`)),
          h('ul', { class: 'chain' }, ((chains && chains[i]) || 'reason chain not loaded').split(' -> ').map(step => h('li', null, step)))));
      });
      if (indexes.length > LIMIT) body.append(h('div', { class: 'more' }, `${fmt(indexes.length - LIMIT)} more`));
    });
    return box;
  }

  function flagsView() {
    const st = state.flags;
    const grouped = assets.map((asset, a) => ({ a, n: flagsOfAsset[a].length })).filter(x => x.n > 0).sort((x, y) => y.n - x.n || assets[x.a].id.localeCompare(assets[y.a].id));
    const list = h('div', { class: 'stack' });
    const q = h('input', { class: 'field', type: 'search', placeholder: 'Filter by asset or feature id', value: st.q, 'aria-label': 'Filter flags' });
    const count = h('p', { class: 'small muted' });
    const fill = () => {
      list.replaceChildren();
      const ql = st.q.toLowerCase();
      const shown = grouped.filter(({ a }) => !ql || assets[a].id.toLowerCase().includes(ql) || flagsOfAsset[a].some(i => features[flags[i][1]].id.toLowerCase().includes(ql)));
      count.textContent = `${fmt(shown.length)} of ${fmt(grouped.length)} flagged assets, ${fmt(flags.length)} open flags. Flags stay until the asset is regenerated and confirmed (media catalog confirm <asset>).`;
      list.append(h('div', { class: 'table-wrap' }, h('table', null,
        h('thead', null, h('tr', null, h('th', null, 'Asset'), h('th', null, 'Status'), h('th', { class: 'num' }, 'Flags'), h('th', null, 'Changed features (first)'))),
        h('tbody', null, shown.slice(0, LIMIT).map(({ a, n }) => h('tr', null,
          h('td', null, h('a', { href: assetHref(a) }, assets[a].title || assets[a].key), h('div', { class: 'idline' }, assets[a].id)),
          h('td', null, chip(assets[a].status)), h('td', { class: 'num' }, fmt(n)),
          h('td', { class: 'small' }, flagsOfAsset[a].slice(0, 4).map((i, k) => [k ? ', ' : '', featureLink(flags[i][1])]), n > 4 ? ` … ${n - 4} more` : '')))))));
    };
    q.addEventListener('input', () => { st.q = q.value.trim(); fill(); });
    fill();
    main.append(card('Open flags', h('div', { class: 'filters', style: 'padding:0 0 12px;border:0' }, q), count, list));
  }

  // ------------------------------------------------------------------ translations

  const KEY_FILTERS = {
    '': 'Every key',
    stale: 'Stale in a language',
    missing: 'Missing in a language',
    note: 'With a translator note',
    glossary: 'Glossary finding',
  };

  function translationsView() {
    const st = state.translations;
    const sel = current.sel !== null && keyIndex.has(current.sel) ? keyIndex.get(current.sel) : null;
    const list = h('div', { class: 'list' });
    const count = h('div', { class: 'count' });
    const q = h('input', { class: 'field', type: 'search', placeholder: 'Filter by key or English text', value: st.q, 'aria-label': 'Filter UI strings' });
    const filter = h('select', { 'aria-label': 'Status' }, Object.entries(KEY_FILTERS).map(([k, v]) => h('option', { value: k }, v)));
    filter.value = st.filter;
    const lang = h('select', { 'aria-label': 'Language' }, h('option', { value: '' }, 'any language'), languages.map(l => h('option', { value: l }, l)));
    lang.value = st.lang;
    let glossaryKeys = null;
    const fill = () => {
      list.replaceChildren();
      const ql = st.q.toLowerCase();
      const langs = st.lang ? [st.lang] : languages;
      const hits = [];
      translations.forEach((t, i) => {
        if (st.filter === 'stale' && !langs.some(l => statusOf(t, l) === 'stale')) return;
        if (st.filter === 'missing' && !langs.some(l => statusOf(t, l) === 'missing')) return;
        if (st.filter === 'note' && !t.note) return;
        if (st.filter === 'glossary' && !(glossaryKeys && glossaryKeys.has(t.key + '|' + (st.lang || '')) )) return;
        if (ql && !matches(ql, t.key, t.en)) return;
        hits.push(i);
      });
      count.textContent = st.filter === 'glossary' && !glossaryKeys ? 'Glossary findings need the resource strings (served or generated from the repository).'
        : `${fmt(hits.length)} of ${fmt(translations.length)} keys`;
      hits.slice(0, LIMIT).forEach(i => {
        const t = translations[i];
        const marks = languages.filter(l => statusOf(t, l) === 'stale' || statusOf(t, l) === 'missing');
        list.append(h('a', { class: 'item' + (i === sel ? ' on' : ''), href: keyHref(t.key) },
          h('span', { class: 't' }, h('span', { class: 'ltr-text' }, t.en), h('span', { class: 'id' }, t.key)),
          marks.length ? chip(marks.length + ' gap' + (marks.length > 1 ? 's' : ''), t.stale ? 's-stale' : 's-missing') : null));
      });
      if (hits.length > LIMIT) list.append(h('div', { class: 'more' }, `${fmt(hits.length - LIMIT)} more: narrow the filter`));
    };
    q.addEventListener('input', () => { st.q = q.value.trim(); fill(); });
    filter.addEventListener('change', () => { st.filter = filter.value; fill(); });
    lang.addEventListener('change', () => { st.lang = lang.value; fill(); });
    fill();
    part('glossary').then(findings => {
      if (!findings) return;
      glossaryKeys = new Set();
      findings.forEach(g => { glossaryKeys.add(g.key + '|' + g.lang); glossaryKeys.add(g.key + '|'); });
      if (st.filter === 'glossary') fill();
    });
    const detail = h('div', { class: 'detail' });
    if (sel === null) {
      detail.append(translationsCard());
      detail.append(glossaryCard());
    } else keyDetail(sel, detail);
    main.append(h('div', { class: 'split' + (sel !== null ? ' has-sel' : '') },
      h('aside', { class: 'card pane-list' }, h('div', { class: 'filters' }, q, filter, lang), count, list), detail));
    const on = list.querySelector('.item.on');
    if (on) on.scrollIntoView({ block: 'nearest' });
  }

  function glossaryCard() {
    const findingsBox = h('div', null, h('p', { class: 'small muted' }, 'Loading glossary findings…'));
    part('glossary').then(findings => {
      findingsBox.replaceChildren();
      if (!findings) { findingsBox.append(h('p', { class: 'small muted' }, 'Glossary findings need the resource strings: run the viewer from the repository (not --no-strings).')); return; }
      if (!findings.length) { findingsBox.append(h('p', { class: 'small muted' }, 'Every translation of a text with a term uses an approved form.')); return; }
      findingsBox.append(h('h4', { style: 'margin:12px 0 6px' }, `Findings (${findings.length}): translations that use none of the approved forms`),
        h('div', { class: 'table-wrap' }, h('table', null, h('tbody', null, findings.slice(0, LIMIT).map(g => h('tr', null,
          h('td', null, g.term), h('td', null, g.lang), h('td', null, h('a', { href: keyHref(g.key) }, g.key)),
          h('td', { class: 'ltr-text', dir: 'auto' }, g.text), h('td', { class: 'small muted', dir: 'auto' }, g.approved.join(', '))))))));
    });
    return card(`Glossary (${glossary.length} terms)`, h('div', { class: 'table-wrap' }, h('table', null,
      h('thead', null, h('tr', null, h('th', null, 'Term'), h('th', null, 'English'), h('th', { class: 'num' }, 'Keys'), h('th', null, 'Approved forms'))),
      h('tbody', null, glossary.map(t => h('tr', null, h('td', null, h('strong', null, t.id), t.note ? h('div', { class: 'small muted' }, t.note) : null),
        h('td', null, (t.en || []).join(', ')), h('td', { class: 'num' }, fmt(t.keys)),
        h('td', { class: 'small' }, Object.entries(t.forms || {}).map(([l, forms]) => h('div', { dir: 'auto' }, h('b', null, l + ' '), forms.join(', '))))))))), findingsBox);
  }

  function keyDetail(i, root) {
    const t = translations[i];
    root.append(card(null, h('div', { class: 'detail-head' }, backLink('translations'),
      h('div', { class: 'title-row' }, h('h2', { class: 'ltr-text' }, t.en)),
      h('div', { class: 'idline' }, t.key, t.set ? '  ·  resource set ' + t.set : ''),
      t.note ? h('p', { class: 'note' }, t.note) : null)));
    const langBox = h('div');
    root.append(card('Languages', langBox));
    const ctxBox = h('div', null, h('p', { class: 'small muted' }, 'Loading context…'));
    root.append(card('Context', ctxBox));
    Promise.all([part('strings'), part('glossary')]).then(([strings, findings]) => {
      const texts = (strings && strings[t.key]) || {};
      const mine = (findings || []).filter(g => g.key === t.key);
      append(langBox, [h('div', { class: 'table-wrap' }, h('table', null, h('tbody', null, languages.map(l => {
        const status = statusOf(t, l);
        const stale = t.stale && t.stale[l];
        return h('tr', { class: 'lang-row' }, h('td', null, l), h('td', null, chip(status, status === 'n/a' ? 'kind' : null)),
          h('td', { dir: 'auto' }, texts[l] !== undefined ? texts[l] : h('span', { class: 'faint small' }, strings ? '(no value)' : '(texts not loaded)'),
            stale ? h('div', { class: 'small muted' }, `made for: “${stale.was}” (stale since ${stale.since}${stale.commit ? ', ' + stale.commit : ''})`) : null,
            mine.filter(g => g.lang === l).map(g => h('div', { class: 'small', style: 'color:var(--flag)' }, `glossary: ${g.term} (approved: ${g.approved.join(', ')})`))));
      })))), texts.comment ? h('p', { class: 'small muted' }, 'resx comment: ' + texts.comment) : null]);
    });
    part('context').then(context => {
      const c = (context && context[t.key]) || {};
      ctxBox.replaceChildren();
      const row = (label, values, href) => values && values.length ? h('div', { style: 'margin-bottom:10px' }, h('div', { class: 'small muted' }, label),
        h('div', { class: 'pills' }, values.map(v => href && href(v) ? h('a', { class: 'pill', href: href(v) }, v) : h('span', { class: 'pill' }, v)))) : null;
      const shotHref = id => assetById.has('screenshot:' + id) ? assetHref(assetById.get('screenshot:' + id)) : null;
      append(ctxBox, [
        row('Placeholders', c.placeholders), row('Plural arguments', c.plural), row('Components', c.components),
        row('data-ui-id around it', c.ui_ids, id => featureById.has(id) ? '#features/' + encodeURIComponent(id) : null),
        row('Features', c.features, id => featureById.has(id) ? '#features/' + encodeURIComponent(id) : null),
        row(`Screenshots${c.screenshots_total ? ' (' + c.screenshots_total + ' in all)' : ''}`, c.screenshots, shotHref),
        row('Documentation pages quoting it', c.docs), row('Glossary terms', c.terms),
      ]);
      if (!ctxBox.childElementCount) ctxBox.append(h('p', { class: 'muted' }, 'No recorded context (media sync writes it).'));
    });
  }

  // ------------------------------------------------------------------ search

  function searchView() {
    const q = (current.sel || '').trim();
    document.getElementById('global-q').value = q;
    const ql = q.toLowerCase();
    if (!ql) { main.append(card(null, h('div', { class: 'empty' }, 'Type in the search box.'))); return; }
    const fs = []; features.forEach((f, i) => { if (matches(ql, f.id, f.title, f.route, f.desc)) fs.push(i); });
    const as = []; assets.forEach((a, i) => { if (matches(ql, a.id, a.title, a.route)) as.push(i); });
    const ks = []; translations.forEach((t, i) => { if (matches(ql, t.key, t.en)) ks.push(i); });
    const group = (title, hits, item) => card(`${title} (${fmt(hits.length)})`, hits.length ? h('div', { class: 'list', style: 'max-height:none' }, hits.slice(0, 50).map(item),
      hits.length > 50 ? h('div', { class: 'more' }, `${fmt(hits.length - 50)} more`) : null) : h('p', { class: 'muted' }, 'Nothing found.'));
    main.append(h('div', { class: 'grid cols-2' },
      group('Features', fs, i => h('a', { class: 'item', href: '#features/' + encodeURIComponent(features[i].id) }, h('span', { class: 't' }, features[i].title, h('span', { class: 'id' }, features[i].id)), kindChip(features[i].kind))),
      h('div', { class: 'stack' },
        group('Assets', as, i => h('a', { class: 'item', href: assetHref(i) }, h('span', { class: 't' }, assets[i].title || assets[i].key, h('span', { class: 'id' }, assets[i].id)), chip(assets[i].status))),
        group('UI strings', ks, i => h('a', { class: 'item', href: keyHref(translations[i].key) }, h('span', { class: 't' }, translations[i].en, h('span', { class: 'id' }, translations[i].key)))))));
  }

  current = parseHash();
  render(true);
})();
