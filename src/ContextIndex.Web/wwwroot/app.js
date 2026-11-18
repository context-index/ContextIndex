'use strict';
const $ = selector => document.querySelector(selector);
const $$ = selector => [...document.querySelectorAll(selector)];
let registry = { projects: [], settings: { indexingMode: 'manual', intervalMinutes: 5, includeCode: true } };
let isAdmin = false;
const notify = (message, error = false) => { const t = $('#toast'); t.textContent = message; t.style.borderColor = error ? '#de7d78' : '#4a7a88'; t.classList.add('show'); clearTimeout(notify.timeout); notify.timeout = setTimeout(() => t.classList.remove('show'), 4500); };
async function api(url, opts = {}) {
  const res = await fetch(url, { credentials: 'same-origin', ...opts, headers: { ...(opts.body ? { 'Content-Type': 'application/json' } : {}), ...(opts.headers || {}) } });
  if (!res.ok) { let error; try { error = (await res.json()).error; } catch {} throw new Error(error || `HTTP ${res.status}`); }
  if (res.status === 204) return null;
  const ct = res.headers.get('content-type') || '';
  return ct.includes('application/json') ? res.json() : res.text();
}
function el(tag, text, className) { const node = document.createElement(tag); if (text !== undefined) node.textContent = text; if (className) node.className = className; return node; }
function option(value, label) { const o = document.createElement('option'); o.value = value; o.textContent = label; return o; }
function showPage(name) { $$('.page').forEach(p => p.classList.toggle('hidden', p.id !== 'page-' + name)); $$('.nav-btn').forEach(b => b.classList.toggle('active', b.dataset.page === name)); $('#crumb').textContent = name.toUpperCase(); if (name === 'overview') loadStats(); if (name === 'projects' || name === 'settings') loadRegistry(); }
$$('.nav-btn').forEach(b => b.addEventListener('click', () => { if (isAdmin) showPage(b.dataset.page); }));
async function session() {
  const info = await api('/api/session');
  isAdmin = info.authenticated;
  $('#auth').classList.toggle('hidden', isAdmin);
  $('#workspace').classList.toggle('hidden', !isAdmin);
  $('#logout').classList.toggle('hidden', !isAdmin);
  $('#auth-status').textContent = isAdmin ? 'Administrator · Secured' : 'Sign-in required';
  if (!isAdmin) {
    $('#auth-title').textContent = info.configured ? 'Welcome back' : 'Set up your workspace';
    $('#auth-help').textContent = info.configured ? 'Sign in with your local administrator password.' : (info.loopback ? 'Create a local administrator password (12+ characters).' : 'First-time setup must be performed from the server itself.');
    $('#auth-submit').textContent = info.configured ? 'Sign in' : 'Create administrator';
    $('#auth-submit').disabled = !info.configured && !info.loopback;
    $('#auth-form').dataset.mode = info.configured ? 'login' : 'setup';
  } else { await Promise.all([loadRegistry(), loadStats()]); }
}
$('#auth-form').addEventListener('submit', async event => {
  event.preventDefault();
  try { await api('/api/' + $('#auth-form').dataset.mode, { method: 'POST', body: JSON.stringify({ password: $('#password').value }) }); $('#password').value = ''; await session(); }
  catch (error) { notify(error.message, true); }
});
$('#logout').addEventListener('click', async () => { try { await api('/api/logout', { method: 'POST' }); await session(); } catch (error) { notify(error.message, true); } });
async function loadStats() {
  if (!isAdmin) return;
  try {
    const s = await api('/api/stats');
    $('#stat-docs').textContent = s.documents.toLocaleString(); $('#stat-projects').textContent = s.projects;
    $('#stat-folders').textContent = s.folders; $('#stat-index').textContent = s.indexing.status;
    $('#last-index').textContent = s.indexing.lastFinished ? `Last run ${new Date(s.indexing.lastFinished).toLocaleString()}` : 'No completed index run';
    $('#index-summary').textContent = `${s.indexing.processed} updated · ${s.indexing.skipped} unchanged · ${s.indexing.failed} errors`;
    $('#activity-meter').style.width = s.indexing.status === 'running' ? '65%' : s.indexing.lastFinished ? '100%' : '0%';
    $('#index-errors').textContent = (s.indexing.errors || []).join('\n');
    const projectStats = await api('/api/stats/projects');
    const statPanel = $('#project-statistics');
    statPanel.replaceChildren();
    if (!projectStats.length) statPanel.append(el('p', 'No indexed project data yet.', 'muted'));
    for (const p of projectStats) {
      const item = el('div', undefined, 'folder-row');
      item.append(el('strong', p.projectId), el('span', `${p.documents} documents · ${p.chunks} chunks · ${p.entities} entities · ${p.relations} links · ${p.vectors} vectors`, 'muted'));
      statPanel.append(item);
    }

  } catch (error) { notify(error.message, true); }
}
async function loadRegistry() {
  if (!isAdmin) return;
  try {
    registry = await api('/api/projects');
    $('#index-mode').value = registry.settings.indexingMode;
    $('#index-interval').value = registry.settings.intervalMinutes;
    $('#include-code').checked = registry.settings.includeCode;
    const s = $('#search-project'); s.replaceChildren(option('', 'All projects'));
    registry.projects.forEach(p => s.append(option(p.id, p.name)));
    renderProjects();
  } catch (error) { notify(error.message, true); }
}
function renderProjects() {
  const container = $('#projects-list'); container.replaceChildren();
  if (!registry.projects.length) { container.append(el('p', 'No projects yet. Create your first workspace on the left.', 'muted')); return; }
  for (const project of registry.projects) {
    const card = el('div', undefined, 'project-item'), title = el('h3', project.name), desc = el('p', project.id + ' · ' + project.folders.length + ' source folder(s)');
    card.append(title, desc);
    for (const folder of project.folders) {
      const row = el('div', undefined, 'folder-row'), info = el('div');
      info.append(el('span', folder.id + ' · '), el('span', folder.kind, 'folder-kind'), el('div', folder.path, 'muted tiny'));
      const remove = el('button', 'Remove', 'button ghost');
      remove.addEventListener('click', async () => { if (!confirm(`Remove folder ${folder.id} from settings? The source files remain untouched.`)) return; try { await updateProject({ ...project, folders: project.folders.filter(f => f.id !== folder.id) }); } catch (e) { notify(e.message, true); } });
      row.append(info, remove); card.append(row);
    }
    const form = el('form', undefined, 'folder-form');
    const id = el('input'); id.placeholder = 'Folder ID'; id.required = true; id.pattern = '[A-Za-z0-9][A-Za-z0-9_-]{0,63}';
    const path = el('input'); path.placeholder = 'Absolute folder path (e.g. C:\\Docs)'; path.required = true;
    const kind = el('select'); kind.append(option('documentation', 'Docs (.md/.txt)'), option('code', 'Code & docs'), option('mixed', 'Mixed'));
    const add = el('button', '+ Add', 'button secondary'); add.type = 'submit'; form.append(id, path, kind, add);
    form.addEventListener('submit', async e => { e.preventDefault(); try { await updateProject({ ...project, folders: [...project.folders, { id: id.value.trim(), path: path.value.trim(), kind: kind.value, enabled: true }] }); notify('Source folder added.'); } catch (error) { notify(error.message, true); } });
    const relatedForm = el('form', undefined, 'folder-form');
    const relatedInput = el('input');
    relatedInput.placeholder = 'Related project IDs (comma separated)';
    relatedInput.value = (project.relatedProjects || []).join(', ');
    relatedInput.setAttribute('aria-label', 'Related project IDs');
    const relatedSave = el('button', 'Save links', 'button secondary'); relatedSave.type = 'submit';
    relatedForm.append(relatedInput, relatedSave);
    relatedForm.addEventListener('submit', async event => {
      event.preventDefault();
      try {
        const relatedProjects = relatedInput.value.split(',').map(s => s.trim()).filter(Boolean);
        await updateProject({ ...project, relatedProjects });
        notify('Related project links saved.');
      } catch (error) { notify(error.message, true); }
    });
    card.append(relatedForm);
    const buttons = el('div'); buttons.style.cssText = 'display:flex;gap:8px;margin-top:12px;flex-wrap:wrap';
    const index = el('button', '↻ Index now', 'button secondary'); index.addEventListener('click', () => runIndex(project.id));
    const remove = el('button', 'Remove project', 'button ghost'); remove.addEventListener('click', async () => { if (!confirm(`Remove ${project.name} from the project registry? Original files will remain untouched.`)) return; try { await api('/api/projects/' + encodeURIComponent(project.id), { method: 'DELETE' }); await loadRegistry(); notify('Project registration removed.'); } catch (error) { notify(error.message, true); } });
    buttons.append(index, remove); card.append(form, buttons); container.append(card);
  }
}
async function updateProject(project) { await api('/api/projects/' + encodeURIComponent(project.id), { method: 'PUT', body: JSON.stringify(project) }); await loadRegistry(); }
$('#project-form').addEventListener('submit', async e => {
  e.preventDefault(); try { await api('/api/projects', { method: 'POST', body: JSON.stringify({ id: $('#project-id').value.trim(), name: $('#project-name').value.trim(), folders: [], enabled: true }) }); e.target.reset(); await loadRegistry(); notify('Project created. Add source folders next.'); }
  catch (error) { notify(error.message, true); }
});
$('#settings-form').addEventListener('submit', async e => {
  e.preventDefault(); try { await api('/api/settings', { method: 'PUT', body: JSON.stringify({ indexingMode: $('#index-mode').value, intervalMinutes: Number($('#index-interval').value), includeCode: $('#include-code').checked }) }); notify('Indexing preferences saved.'); }
  catch (error) { notify(error.message, true); }
});
async function runIndex(projectId = null) {
  notify('Indexing started. Please wait…');
  try { const job = await api('/api/index', { method: 'POST', body: JSON.stringify({ projectId }) }); notify(`Indexing complete: ${job.processed} updated, ${job.skipped} unchanged, ${job.failed} failed.`, job.failed > 0); await loadStats(); }
  catch (error) { notify(error.message, true); }
}
$('#index-all').addEventListener('click', () => runIndex());
$('#search-form').addEventListener('submit', async e => {
  e.preventDefault(); const q = $('#query').value.trim(), scope = $('#search-project').value;
  if (!q) return; $('#search-count').textContent = 'Searching…'; $('#search-results').replaceChildren();
  try {
    const params = new URLSearchParams({ q, limit: '10', mode: $('#search-mode').value });
    if (scope) params.set('project', scope); else params.set('allProjects', 'true');
    const hits = await api('/api/search?' + params);
    $('#search-count').textContent = `${hits.length} indexed result(s)`;
    for (const hit of hits) {
      const card = el('article', undefined, 'result'), title = el('h3', hit.title), meta = el('small', `${hit.projectId} / ${hit.path} · L${hit.startLine}–${hit.endLine} · ${hit.source}`), preview = el('pre', hit.text.slice(0, 1400));
      const copy = el('button', 'Copy citation', 'button ghost');
      copy.addEventListener('click', async () => { try { await navigator.clipboard.writeText(`${hit.projectId}/${hit.path}:${hit.startLine}-${hit.endLine}`); notify('Citation copied.'); } catch { notify('Clipboard unavailable.', true); } });
      card.append(title, meta, preview, copy); $('#search-results').append(card);
    }
  } catch (error) { $('#search-count').textContent = 'Search unavailable'; notify(error.message, true); }
});
session().catch(error => notify(error.message, true));

// Storage provider selection applies on the next server restart; passwords never appear in the browser.
async function loadStorageSettings() {
  try {
    const result = await api('/api/settings/storage');
    $('#storage-provider').value = result.provider;
    $('#storage-state').textContent = result.provider === 'postgres'
      ? 'PostgreSQL is active.' : 'SQLite is active. PostgreSQL requires a server-side connection string.';
  } catch { /* Preferences are available after signing in. */ }
}
$('#storage-form').addEventListener('submit', async e => {
  e.preventDefault();
  try {
    const result = await api('/api/settings/storage', {
      method: 'PUT', body: JSON.stringify({ provider: $('#storage-provider').value })
    });
    notify(result.restartRequired ? 'Saved. Restart the server and rebuild the index.' : 'Database preference saved.');
    await loadStorageSettings();
  } catch (err) { notify(err.message, true); }
});
const originalLoadProjectsForStorage = document.querySelector('[data-page="settings"]');
originalLoadProjectsForStorage?.addEventListener('click', loadStorageSettings);

const interfaceTexts = {
  en: { overview:'Overview', search:'Knowledge search', projects:'Projects & sources', settings:'Indexing settings',
    developers:'Developer API', overviewTitle:'Workspace overview',searchTitle:'Search the index',
    projectsTitle:'Projects & folders',settingsTitle:'Indexing settings',developersTitle:'Developer API',
    activity:'Index activity',quickstart:'Quick start',projectStats:'Per-project indexing statistics',
    registered:'Registered projects',addProject:'Add a project',apiReference:'API reference',
    mcpConnection:'MCP connection',databaseProvider:'Database provider',indexAll:'Index all projects' },
  de: { overview:'Übersicht', search:'Wissenssuche', projects:'Projekte & Quellen',settings:'Indexierung',
    developers:'Entwickler-API',overviewTitle:'Arbeitsbereich – Übersicht',searchTitle:'Index durchsuchen',
    projectsTitle:'Projekte & Verzeichnisse',settingsTitle:'Indexierungseinstellungen',developersTitle:'Entwickler-API',
    activity:'Indexierungsaktivität',quickstart:'Erste Schritte',projectStats:'Statistik pro Projekt',
    registered:'Registrierte Projekte',addProject:'Projekt hinzufügen',apiReference:'API-Referenz',
    mcpConnection:'MCP-Verbindung',databaseProvider:'Datenbankanbieter',indexAll:'Alle Projekte indexieren' }
};
function applyLanguage(lang) {
  if (!interfaceTexts[lang]) lang = 'en';
  document.documentElement.lang = lang;
  $('#language').value = lang;
  document.querySelectorAll('[data-i18n]').forEach(node => {
    const translation = interfaceTexts[lang][node.dataset.i18n];
    if (translation) node.textContent = translation;
  });
  try { localStorage.setItem('contextindex.language', lang); } catch { /* Private browsing can deny storage. */ }
}
$('#language').addEventListener('change', e => applyLanguage(e.target.value));
let preferredLanguage;
try { preferredLanguage = localStorage.getItem('contextindex.language'); } catch { /* Ignore blocked storage. */ }
applyLanguage(preferredLanguage || (navigator.language.startsWith('de') ? 'de' : 'en'));
