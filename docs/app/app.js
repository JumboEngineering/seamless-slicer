// Seamless Slicer Web App – main UI controller
import {
  BAMBU_PRINTERS,
  BAMBU_PLATES,
  BAMBU_MATERIALS,
  SETTINGS_SCHEMA,
  DEFAULT_COLLAPSED,
  WEB_L10N_EN,
  settingsToIni,
  parseIniInto,
} from './settings-schema.js?v=15';
import { LayerView2D } from './view2d.js?v=14';
import { GcodeView3D } from './view3d.js?v=14';
import {
  saveBambuTemplateToDb,
  loadBambuTemplateFromDb,
  clearBambuTemplateFromDb,
} from './bambu-store.js?v=14';

const THEMES = {
  light: {
    view: '#ffffff',
    plate: '#fafafb',
    gridFine: '#e8e8ec',
    gridCoarse: '#c8c8d0',
    gridBorder: '#a0a0aa',
    outline: '#aaaab4',
    viewText: '#6e6e78',
    dot: '#141418',
  },
  dark: {
    view: '#1e1f22',
    plate: '#2c2e32',
    gridFine: '#34363b',
    gridCoarse: '#464950',
    gridBorder: '#70737c',
    outline: '#5f626a',
    viewText: '#9699a0',
    dot: '#ffffff',
  },
};

const SAMPLES = [
  { id: 'wing', file: 'samples/wing.stl?v=3', name: 'Foil_mit_Loch.stl', label: 'Tragfläche (Schalenmodus)', initialLayerPct: 0.2, patch: { Shell: 1, ShellHoleCut: 1, WallW: 0.6, RibW: 0.4, RibSpacing: 22, RibDepth: 4, ShellGrowAngle: 50, ShellLight: 100, ShellMinDepth: 2.0, ShellMidLink: 0, BottomLayers: 3 } },
  { id: 'tropfen', file: 'samples/tropfen-hohl.stl', name: 'Tropfen_hohl.stl', label: 'Hohler Tropfen (Innenwand)', patch: { Shell: 0, RibDepth: 5, RibSpacing: 12, InnerRibs: 1, NearGap: 0, BottomLayers: 3 } },
  { id: 'sechseck', file: 'samples/sechseck.stl', name: 'Sechseck.stl', label: 'Sechseck mit Loch (Ring-Modus)', patch: { Shell: 1, ShellHoleCut: 0, RibSpacing: 15, RibDepth: 4, BottomLayers: 3 } },
  { id: 'vase', file: 'samples/vase-wellen.stl', name: 'Vase_Wellen.stl', label: 'Wellenvase (Schalenmodus)', patch: { Shell: 1, ShellHoleCut: 0, InnerRibs: 1, RibDepth: 4, RibSpacing: 15, BottomLayers: 10, TopLayers: 5 } },
];

const SAMPLE_RESET_KEYS = [
  'Scale', 'IslandBridge', 'RibDepth', 'RibSpacing', 'InnerRibs', 'NearGap',
  'Shell', 'ShellHoleCut', 'ShellGrowAngle', 'ShellLight', 'ShellMinDepth', 'ShellMidLink',
  'WallW', 'RibW', 'BottomLayers', 'TopLayers',
];

// ---- DOM references
const $ = (id) => document.getElementById(id);
const root = document.documentElement;
const fileInput = $('fileInput');
const iniInput = $('iniInput');
const bambuInput = $('bambuInput');
const btnOpen = $('btnOpen');
const btnSave = $('btnSave');
const btnSaveBambu = $('btnSaveBambu');
const btnBambu = $('btnBambu');
const btnBambuLabel = $('btnBambuLabel');
const bambuModal = $('bambuModal');
const modalBambuPrinter = $('modalBambuPrinter');
const modalBambuPlate = $('modalBambuPlate');
const modalBambuMaterial = $('modalBambuMaterial');
const modalBambuPlateRow = $('modalBambuPlateRow');
const modalBambuMatRow = $('modalBambuMatRow');
const bambuStatusBox = $('bambuStatusBox');
const bambuStatusTitle = $('bambuStatusTitle');
const bambuStatusMeta = $('bambuStatusMeta');
const btnBambuChoose = $('btnBambuChoose');
const btnBambuClear = $('btnBambuClear');
const sampleSelect = $('sampleSelect');
const statusEl = $('statusText');
const progressBar = $('progressBar');
const progressFill = $('progressFill');
const warningsBar = $('warningsBar');
const settingsContainer = $('settingsContainer');
const startGEl = $('startG');
const endGEl = $('endG');
const layerSlider = $('layerSlider');
const layerLabel = $('layerLabel');
const btnPrevLayer = $('btnPrevLayer');
const btnNextLayer = $('btnNextLayer');
const timeVal = $('timeVal');
const weightVal = $('weightVal');
const partsVal = $('partsVal');
const emptyCta = $('emptyCta');
const dropOverlay = $('dropOverlay');
const viewsStage = $('viewsStage');
const sidebarEl = $('sidebar');

// ---- State
let lang = localStorage.getItem('ss-lang') || ((navigator.language || 'de').toLowerCase().startsWith('de') ? 'de' : 'en');
let dark = (localStorage.getItem('ss-theme') || (matchMedia('(prefers-color-scheme: dark)').matches ? 'dark' : 'light')) === 'dark';
let viewMode = window.innerWidth <= 960 ? '3d' : 'split';
let dictEn = { ...WEB_L10N_EN };
let defaultSettings = null;
let settings = null;
let collapsed = new Set(DEFAULT_COLLAPSED);

let worker = null;
let reqId = 0;
const pending = new Map();
let engineReady = false;
let busy = false;
let pendingSlice = false;
let sliceTimer = null;

let modelName = '';
let modelLoaded = false;
let bambuTpl = null; // { fileName, info }
let lastSlice = null;
let lastModelSeq = 0;
let slicedModelSeq = -1;
let nextModelLayerPct = 0.4;
let currentLayerIdx = 0;
let layerFetchSeq = 0;
let layerCache = new Map();
let statusState = { key: 'Slicer-Engine wird geladen…', args: [], busy: true };

const fieldWidgets = new Map(); // key -> { def, input, chk, labelEl, unitEl }
const catBlocks = new Map();    // key -> { block, titleEl }
const noteEls = [];             // { el, de }

function t(de) {
  if (lang !== 'en' || !de) return de || '';
  return dictEn[de] || de;
}

function tf(deFmt, ...args) {
  let s = t(deFmt);
  args.forEach((v, i) => {
    s = s.replace(new RegExp(`\\{${i}(?::[^}]*)?\\}`, 'g'), String(v));
  });
  return s;
}

function fmtNum(v, dec = 0) {
  const n = Number(v);
  if (!Number.isFinite(n)) return '0';
  return n.toLocaleString(lang === 'de' ? 'de-DE' : 'en-US', {
    minimumFractionDigits: dec,
    maximumFractionDigits: dec,
    useGrouping: false,
  });
}

function fmtInt(v) {
  return Math.round(v).toLocaleString(lang === 'de' ? 'de-DE' : 'en-US');
}

function fmtDim(v) {
  return Number(v).toLocaleString(lang === 'de' ? 'de-DE' : 'en-US', {
    minimumFractionDigits: 0,
    maximumFractionDigits: 1,
    useGrouping: false,
  });
}

function getThemeColors() {
  return dark ? THEMES.dark : THEMES.light;
}

// ---- Views
const view2d = new LayerView2D($('canvas2d'), getThemeColors, t);
const view3d = new GcodeView3D($('canvas3d'), getThemeColors);

// ---- Worker bridge
function callWorker(cmd, payload = {}, transfers = []) {
  return new Promise((resolve, reject) => {
    const id = ++reqId;
    pending.set(id, { resolve, reject });
    worker.postMessage({ id, cmd, ...payload }, transfers);
  });
}

function initWorker() {
  worker = new Worker('./app/worker.js?v=7', { type: 'module' });
  worker.onmessage = (ev) => {
    const msg = ev.data;
    if (msg.type === 'progress') {
      const p = Math.max(0, Math.min(100, msg.pct | 0));
      progressBar.classList.add('active');
      progressFill.style.width = `${p}%`;
      setStatus('Slicen… {0} %', [p], true);
      return;
    }
    if (msg.type === 'stepStatus') {
      if (msg.stage === 'loading') setStatus('STEP-Umwandler wird geladen…', [], true);
      else setStatus('STEP wird im Browser umgewandelt (Open CASCADE)…', [], true);
      return;
    }
    const p = pending.get(msg.id);
    if (!p) return;
    pending.delete(msg.id);
    if (msg.ok) p.resolve(msg.data);
    else p.reject(new Error(msg.error || 'Worker error'));
  };
  worker.onerror = (err) => {
    setStatus('Laden fehlgeschlagen.', [], false);
    console.error('Worker error:', err);
  };
}

// ---- Status & UI helpers
function setStatus(key, args = [], isBusy = false) {
  statusState = { key, args, busy: isBusy };
  renderStatus();
}

function renderStatus() {
  statusEl.textContent = tf(statusState.key, ...statusState.args);
  statusEl.classList.toggle('busy', !!statusState.busy);
  if (!statusState.busy) {
    progressBar.classList.remove('active');
    progressFill.style.width = '0%';
  }
}

function getActiveBambuMode() {
  const pid = settings?.BambuPrinter || 'none';
  if (pid === 'custom' && bambuTpl) {
    const shortName = bambuTpl.info.printerName.replace(/^Bambu Lab\s+/i, '').replace(/\s*0\.\d+\s*nozzle/i, '').trim() || 'Bambu';
    return { mode: 'custom', shortName, tpl: bambuTpl };
  }
  const preset = BAMBU_PRINTERS.find((p) => p.value === pid && p.bedX);
  if (preset) {
    return { mode: 'preset', preset, shortName: preset.short };
  }
  return { mode: 'none', shortName: '' };
}

function populateSelectOptions(selEl, options) {
  const prev = selEl.value;
  selEl.innerHTML = '';
  for (const opt of options) {
    const o = document.createElement('option');
    o.value = opt.value;
    o.textContent = t(opt.label);
    selEl.appendChild(o);
  }
  if (prev && options.some((o) => o.value === prev)) selEl.value = prev;
}

function syncBambuControls() {
  const bm = getActiveBambuMode();
  const isPreset = bm.mode === 'preset';
  const pid = settings?.BambuPrinter || 'none';
  const plate = settings?.BambuPlate || 'textured_pei';
  const mat = settings?.BambuMaterial || 'PLA';

  if (modalBambuPrinter) modalBambuPrinter.value = pid;
  if (modalBambuPlate) modalBambuPlate.value = plate;
  if (modalBambuMaterial) modalBambuMaterial.value = mat;
  if (modalBambuPlateRow) modalBambuPlateRow.hidden = !isPreset;
  if (modalBambuMatRow) modalBambuMatRow.hidden = !isPreset;

  const wPlate = fieldWidgets.get('BambuPlate');
  if (wPlate) {
    wPlate.rowEl.classList.toggle('field-disabled', !isPreset);
    if (wPlate.sel) wPlate.sel.disabled = !isPreset;
  }
}

function updateButtons() {
  btnOpen.disabled = !engineReady || busy;
  sampleSelect.disabled = !engineReady || busy;
  btnBambu.disabled = !engineReady || busy;
  const hasG = !!(lastSlice && lastSlice.hasGcode);
  btnSave.disabled = !engineReady || busy || !hasG;

  const bm = getActiveBambuMode();
  const bambuActive = bm.mode !== 'none';
  btnSaveBambu.hidden = !bambuActive;
  btnSaveBambu.disabled = !engineReady || busy || !hasG || !bambuActive;
  btnBambu.classList.toggle('active', bambuActive);

  if (bm.mode === 'preset') {
    btnBambuLabel.textContent = `${bm.shortName} ✓`;
    btnBambu.title = tf('Bambu-Profil aktiv: {0} ({1}×{2}×{3} mm)', bm.preset.label, bm.preset.bedX, bm.preset.bedY, bm.preset.bedZ);
  } else if (bm.mode === 'custom') {
    btnBambuLabel.textContent = `${bm.shortName} ✓`;
    btnBambu.title = tf('Bambu-Vorlage aktiv: {0} ({1}×{2}×{3} mm)', bambuTpl.info.printerName, bambuTpl.info.bedX, bambuTpl.info.bedY, bambuTpl.info.bedZ);
  } else {
    btnBambuLabel.textContent = t('Bambu .3mf');
    btnBambu.title = t('Bambu Lab Export (.gcode.3mf)');
  }

  if (bambuTpl) {
    bambuStatusBox.hidden = false;
    bambuStatusTitle.textContent = `${t('Aktive Vorlage:')} ${bambuTpl.info.printerName}`;
    bambuStatusMeta.textContent = `${bambuTpl.fileName} · ${bambuTpl.info.bedX}×${bambuTpl.info.bedY}×${bambuTpl.info.bedZ} mm · Ø ${fmtNum(bambuTpl.info.nozzleDia, 2)} mm · ${bambuTpl.info.nozzleT}/${bambuTpl.info.bedT} °C`;
    btnBambuClear.hidden = false;
    btnBambuChoose.textContent = t('Vorlage wechseln…');
  } else {
    bambuStatusBox.hidden = true;
    btnBambuClear.hidden = true;
    btnBambuChoose.textContent = t('Vorlage auswählen (.gcode.3mf)…');
  }

  syncBambuControls();

  const hasLayers = !!(lastSlice && lastSlice.layerCount > 0);
  layerSlider.disabled = !hasLayers;
  btnPrevLayer.disabled = !hasLayers || currentLayerIdx <= 0;
  btnNextLayer.disabled = !hasLayers || currentLayerIdx >= (lastSlice ? lastSlice.layerCount - 1 : 0);
}

// ---- Persistence (localStorage)
const LS_SETTINGS_KEY = 'ss-web-settings-v1';
const LS_COLLAPSED_KEY = 'ss-web-collapsed-v1';

function loadPersistedSettings() {
  settings = { ...defaultSettings };
  try {
    const raw = localStorage.getItem(LS_SETTINGS_KEY);
    if (raw) {
      const saved = JSON.parse(raw);
      for (const k of Object.keys(defaultSettings)) {
        if (saved[k] !== undefined && saved[k] !== null) settings[k] = saved[k];
      }
    }
    const colRaw = localStorage.getItem(LS_COLLAPSED_KEY);
    if (colRaw) collapsed = new Set(JSON.parse(colRaw));
  } catch { /* ignore */ }
}

function savePersistedSettings() {
  if (!settings) return;
  try {
    localStorage.setItem(LS_SETTINGS_KEY, JSON.stringify(settings));
    localStorage.setItem(LS_COLLAPSED_KEY, JSON.stringify(Array.from(collapsed)));
  } catch { /* ignore */ }
}

// ---- Settings Sidebar Builder
function clamp(v, a, b) {
  return v < a ? a : (v > b ? b : v);
}

function roundDec(v, dec) {
  const f = Math.pow(10, dec);
  return Math.round(v * f) / f;
}

function parseLocaleNum(str) {
  const clean = String(str).trim().replace(',', '.');
  if (!clean) return NaN;
  return Number(clean);
}

function buildSettingsUI() {
  settingsContainer.innerHTML = '';
  fieldWidgets.clear();
  catBlocks.clear();
  noteEls.length = 0;

  let currentBody = null;

  for (const item of SETTINGS_SCHEMA) {
    if (item.type === 'cat') {
      const block = document.createElement('div');
      block.className = 'cat-block' + (collapsed.has(item.key) ? ' collapsed' : '');

      const hdr = document.createElement('button');
      hdr.type = 'button';
      hdr.className = 'cat-hdr';
      const arrow = document.createElement('span');
      arrow.className = 'arrow';
      arrow.textContent = '▾';
      const title = document.createElement('span');
      title.textContent = t(item.label);
      const line = document.createElement('span');
      line.className = 'line';
      hdr.append(arrow, title, line);

      const body = document.createElement('div');
      body.className = 'cat-body';

      hdr.addEventListener('click', () => {
        const isCol = block.classList.toggle('collapsed');
        if (isCol) collapsed.add(item.key);
        else collapsed.delete(item.key);
        savePersistedSettings();
      });

      block.append(hdr, body);
      settingsContainer.appendChild(block);
      catBlocks.set(item.key, { block, titleEl: title, de: item.label });
      currentBody = body;
      continue;
    }

    if (item.type === 'note') {
      const note = document.createElement('div');
      note.className = 'cat-note';
      note.textContent = t(item.label);
      currentBody.appendChild(note);
      noteEls.push({ el: note, de: item.label });
      continue;
    }

    if (item.type === 'select') {
      const row = document.createElement('div');
      row.className = 'field-row select-row';
      const lbl = document.createElement('label');
      lbl.className = 'field-label';
      lbl.textContent = t(item.label);
      const sel = document.createElement('select');
      sel.className = 'field-select';
      sel.id = `set_${item.key}`;
      lbl.htmlFor = sel.id;
      populateSelectOptions(sel, item.options);
      sel.value = settings[item.key] || item.options[0].value;
      if (item.tip) row.title = t(item.tip);

      sel.addEventListener('change', () => {
        if (item.key === 'BambuPrinter') applyBambuPrinterSelection(sel.value);
        else if (item.key === 'BambuPlate') applyBambuPlateSelection(sel.value);
        else if (item.key === 'BambuMaterial') applyBambuMaterialSelection(sel.value);
        else {
          settings[item.key] = sel.value;
          savePersistedSettings();
        }
      });

      row.append(lbl, sel);
      currentBody.appendChild(row);
      fieldWidgets.set(item.key, { def: item, sel, labelEl: lbl, rowEl: row });
      continue;
    }

    if (item.type === 'bool') {
      const row = document.createElement('div');
      row.className = 'field-row bool-row';
      const lbl = document.createElement('label');
      lbl.className = 'field-label';
      lbl.textContent = t(item.label);
      const wrap = document.createElement('div');
      wrap.className = 'chk-wrap';
      const chk = document.createElement('input');
      chk.type = 'checkbox';
      chk.id = `set_${item.key}`;
      lbl.htmlFor = chk.id;
      chk.checked = (settings[item.key] || 0) > 0.5;
      if (item.tip) {
        row.title = t(item.tip);
      }
      chk.addEventListener('change', () => {
        settings[item.key] = chk.checked ? 1 : 0;
        savePersistedSettings();
        requestSlice();
      });
      wrap.appendChild(chk);
      row.append(lbl, wrap);
      currentBody.appendChild(row);
      fieldWidgets.set(item.key, { def: item, chk, labelEl: lbl, rowEl: row });
      continue;
    }

    if (item.type === 'num') {
      const row = document.createElement('div');
      row.className = 'field-row';
      const lbl = document.createElement('label');
      lbl.className = 'field-label';
      lbl.textContent = t(item.label);

      const box = document.createElement('div');
      box.className = 'num-box';
      const input = document.createElement('input');
      input.type = 'text';
      input.inputMode = 'decimal';
      input.id = `set_${item.key}`;
      lbl.htmlFor = input.id;
      input.value = fmtNum(clamp(settings[item.key], item.min, item.max), item.dec);

      const unitEl = document.createElement('span');
      unitEl.className = 'unit';
      unitEl.textContent = item.unit ? t(item.unit) : '';

      if (item.tip) row.title = t(item.tip);

      const commit = (rawVal) => {
        const parsed = typeof rawVal === 'number' ? rawVal : parseLocaleNum(input.value);
        if (Number.isFinite(parsed)) {
          const clamped = roundDec(clamp(parsed, item.min, item.max), item.dec);
          const changed = clamped !== settings[item.key];
          settings[item.key] = clamped;
          input.value = fmtNum(clamped, item.dec);
          if (changed) {
            if (item.key === 'BedX' || item.key === 'BedY') {
              view3d.setBed(settings.BedX, settings.BedY);
            }
            savePersistedSettings();
            requestSlice();
          }
        } else {
          input.value = fmtNum(settings[item.key], item.dec);
        }
      };

      const step = (dir) => {
        const cur = parseLocaleNum(input.value);
        const base = Number.isFinite(cur) ? cur : settings[item.key];
        commit(base + dir * item.inc);
        input.select();
      };

      input.addEventListener('blur', () => commit());
      input.addEventListener('focus', () => input.select());
      input.addEventListener('keydown', (e) => {
        if (e.key === 'Enter') { e.preventDefault(); commit(); input.select(); }
        else if (e.key === 'Escape') { e.preventDefault(); input.value = fmtNum(settings[item.key], item.dec); input.select(); }
        else if (e.key === 'ArrowUp') { e.preventDefault(); step(1); }
        else if (e.key === 'ArrowDown') { e.preventDefault(); step(-1); }
      });
      input.addEventListener('wheel', (e) => {
        if (document.activeElement !== input) return;
        e.preventDefault();
        step(e.deltaY < 0 ? 1 : -1);
      }, { passive: false });

      box.addEventListener('click', (e) => {
        if (e.target !== input) { input.focus(); input.select(); }
      });

      box.append(input, unitEl);
      row.append(lbl, box);
      currentBody.appendChild(row);
      fieldWidgets.set(item.key, { def: item, input, labelEl: lbl, unitEl, rowEl: row });
    }
  }

  const hint = document.createElement('div');
  hint.className = 'sidebar-hint';
  const hintDe =
    'Kategorien per Klick auf die Überschrift ein- und ausklappen.\n\n' +
    'Rippen ragen von der Außenwand nach innen und kreuzen sich diagonal (Rautenmuster). ' +
    'Die Spitze berührt die gegenüberliegende Wand nicht – wo es zu eng ist, wird die Rippe gekürzt oder weggelassen. ' +
    'In Ecken laufen die Rippen über die Winkelhalbierende, bis sie die Rippen der anderen Wand berühren, und verschweißen dort.';
  hint.textContent = t(hintDe);
  settingsContainer.appendChild(hint);
  noteEls.push({ el: hint, de: hintDe });

  startGEl.value = settings.StartG || '';
  endGEl.value = settings.EndG || '';
}

function syncSettingsToUI() {
  for (const [key, w] of fieldWidgets.entries()) {
    if (w.chk) w.chk.checked = (settings[key] || 0) > 0.5;
    if (w.input) w.input.value = fmtNum(clamp(settings[key], w.def.min, w.def.max), w.def.dec);
    if (w.sel) w.sel.value = settings[key] || w.def.options[0].value;
  }
  startGEl.value = settings.StartG || '';
  endGEl.value = settings.EndG || '';
  for (const [key, c] of catBlocks.entries()) {
    c.block.classList.toggle('collapsed', collapsed.has(key));
  }
  view3d.setBed(settings.BedX, settings.BedY);
  syncBambuControls();
}

function refreshLanguageUI() {
  root.lang = lang;
  root.dataset.lang = lang;
  document.querySelectorAll('[data-lang-btn]').forEach((b) => {
    b.classList.toggle('active', b.dataset.langBtn === lang);
  });
  document.querySelectorAll('[data-i18n]').forEach((el) => {
    el.textContent = t(el.dataset.i18n);
  });
  document.querySelectorAll('[data-i18n-title]').forEach((el) => {
    el.title = t(el.dataset.i18nTitle);
  });

  // Update sample dropdown labels
  Array.from(sampleSelect.options).forEach((opt) => {
    if (opt.dataset.i18n) opt.textContent = t(opt.dataset.i18n);
  });

  // Update settings labels, units, tooltips, notes
  for (const [, c] of catBlocks.entries()) {
    c.titleEl.textContent = t(c.de);
  }
  for (const n of noteEls) {
    n.el.textContent = t(n.de);
  }
  for (const [key, w] of fieldWidgets.entries()) {
    w.labelEl.textContent = t(w.def.label);
    if (w.unitEl) w.unitEl.textContent = w.def.unit ? t(w.def.unit) : '';
    if (w.def.tip) w.rowEl.title = t(w.def.tip);
    if (w.input) w.input.value = fmtNum(settings[key], w.def.dec);
    if (w.sel) {
      populateSelectOptions(w.sel, w.def.options);
      w.sel.value = settings[key] || w.def.options[0].value;
    }
  }
  if (modalBambuPrinter) {
    populateSelectOptions(modalBambuPrinter, BAMBU_PRINTERS);
    if (settings) modalBambuPrinter.value = settings.BambuPrinter || 'none';
  }
  if (modalBambuPlate) {
    populateSelectOptions(modalBambuPlate, BAMBU_PLATES);
    if (settings) modalBambuPlate.value = settings.BambuPlate || 'textured_pei';
  }
  if (modalBambuMaterial) {
    populateSelectOptions(modalBambuMaterial, BAMBU_MATERIALS);
    if (settings) modalBambuMaterial.value = settings.BambuMaterial || 'PLA';
  }

  renderStatus();
  updateButtons();
  updateTotalsUI();
  updateLayerLabelUI();
  view2d.draw();

  // Re-translate warnings from WASM without re-slicing
  if (engineReady && lastSlice) {
    callWorker('getWarnings', { english: lang === 'en' })
      .then((ws) => {
        if (lastSlice) {
          lastSlice.warnings = ws;
          updateWarningsUI();
        }
      })
      .catch(() => {});
  }
}

function applyTheme() {
  root.dataset.theme = dark ? 'dark' : 'light';
  localStorage.setItem('ss-theme', dark ? 'dark' : 'light');
  $('btnTheme').classList.toggle('active', dark);
  view2d.draw();
  view3d.render();
}

function applyViewMode(mode) {
  viewMode = mode;
  viewsStage.classList.remove('mode-2d', 'mode-3d', 'mode-split');
  viewsStage.classList.add(`mode-${mode}`);
  document.querySelectorAll('[data-view-mode]').forEach((b) => {
    b.classList.toggle('active', b.dataset.viewMode === mode);
  });
  requestAnimationFrame(() => {
    view2d.resize();
    view3d.resize();
  });
}

// ---- Totals, Layer Label & Warnings
function updateTotalsUI() {
  const st = lastSlice?.stats;
  if (!st) {
    timeVal.textContent = t('Druckzeit: –');
    weightVal.textContent = t('Gewicht: –');
    partsVal.textContent = '';
    return;
  }
  const mins = Math.round(st.timeS / 60);
  const h = Math.floor(mins / 60);
  const m = String(mins % 60).padStart(2, '0');
  timeVal.textContent = tf('Druckzeit: {0} h {1:00} min', h, m);
  weightVal.textContent = tf('Gewicht: {0:0.0} g', fmtNum(st.grams, 1));
  const pg = st.partGrams || [0, 0, 0, 0];
  partsVal.textContent = tf(
    'Wände {0:0.0} g · Rippen {1:0.0} g\nBoden/Deckel {2:0.0} g · Brim {3:0.0} g',
    fmtNum(pg[0], 1), fmtNum(pg[1], 1), fmtNum(pg[2], 1), fmtNum(pg[3], 1)
  ).replace('\n', ' · ');
}

function updateWarningsUI() {
  const ws = lastSlice?.warnings || [];
  if (ws.length === 0) {
    warningsBar.classList.remove('visible');
    warningsBar.innerHTML = '';
    return;
  }
  warningsBar.classList.add('visible');
  const ul = document.createElement('ul');
  for (const w of ws) {
    const li = document.createElement('li');
    li.textContent = w;
    ul.appendChild(li);
  }
  warningsBar.innerHTML = '';
  warningsBar.appendChild(ul);
}

function updateLayerLabelUI(layerData) {
  if (!lastSlice || lastSlice.layerCount === 0) {
    layerLabel.textContent = '';
    return;
  }
  const L = layerData || layerCache.get(currentLayerIdx);
  if (!L) {
    layerLabel.textContent = `${currentLayerIdx + 1}/${lastSlice.layerCount}`;
    return;
  }
  const kindStr = L.spiral
    ? tf('{0} Rippen', L.ribs)
    : t(currentLayerIdx > lastSlice.layerCount / 2 ? 'Deckel' : 'Boden');
  layerLabel.textContent = tf(
    'Schicht {0}/{1} · Z {2:0.00} mm · {3}',
    currentLayerIdx + 1,
    lastSlice.layerCount,
    fmtNum(L.z1, 2),
    kindStr
  );
}

async function selectLayer(idx) {
  if (!lastSlice || lastSlice.layerCount === 0) return;
  const clamped = Math.max(0, Math.min(lastSlice.layerCount - 1, idx | 0));
  currentLayerIdx = clamped;
  layerSlider.value = String(clamped);
  view3d.setShowLayer(clamped);
  updateButtons();

  if (layerCache.has(clamped)) {
    const L = layerCache.get(clamped);
    view2d.setLayer(L);
    updateLayerLabelUI(L);
    return;
  }

  const seq = ++layerFetchSeq;
  try {
    const L = await callWorker('getLayer2D', { index: clamped });
    if (seq !== layerFetchSeq) return;
    if (layerCache.size > 80) layerCache.clear();
    layerCache.set(clamped, L);
    view2d.setLayer(L);
    updateLayerLabelUI(L);
  } catch (err) {
    console.error('Layer fetch failed:', err);
  }
}

// ---- Model Loading & Slicing
async function loadModelBuffer(buffer, name) {
  if (!engineReady || busy) return;
  const lower = name.toLowerCase();
  const isStep = lower.endsWith('.step') || lower.endsWith('.stp');
  busy = true;
  updateButtons();
  warningsBar.classList.remove('visible');

  try {
    let info;
    if (isStep) {
      setStatus('STEP wird im Browser umgewandelt (Open CASCADE)…', [], true);
      info = await callWorker('loadStep', { buffer, english: lang === 'en' }, [buffer]);
    } else {
      info = await callWorker('loadStl', { buffer, english: lang === 'en' }, [buffer]);
    }
    modelName = name;
    modelLoaded = true;
    lastModelSeq++;
    document.title = `Seamless Slicer – ${name}`;
    emptyCta.classList.add('hidden');
    setStatus(
      '{0}: {1:N0} Dreiecke, {2:0.#} × {3:0.#} × {4:0.#} mm',
      [name, fmtInt(info.triCount), fmtDim(info.maxX - info.minX), fmtDim(info.maxY - info.minY), fmtDim(info.maxZ - info.minZ)],
      false
    );
    busy = false;
    await doSlice();
  } catch (err) {
    busy = false;
    setStatus('Laden fehlgeschlagen.', [], false);
    alert(`${t('Modell konnte nicht geladen werden:')}\n${err.message || err}`);
    updateButtons();
  }
}

async function loadFile(file) {
  if (!file) return;
  const lower = file.name.toLowerCase();
  if (lower.endsWith('.ini')) {
    const txt = await file.text();
    applyIniText(txt);
    return;
  }
  if (lower.endsWith('.3mf')) {
    await loadBambuTemplateFile(file);
    return;
  }
  const buf = await file.arrayBuffer();
  nextModelLayerPct = 0.4;
  await loadModelBuffer(buf, file.name);
}

function applyBambuPrinterSelection(val) {
  if (!settings) return;
  if (val === 'custom') {
    if (!bambuTpl) {
      // Revert visual dropdown until a template file is actually chosen, then prompt file picker
      syncSettingsToUI();
      bambuInput.click();
      return;
    }
    settings.BambuPrinter = 'custom';
    if (bambuTpl.info.bedX >= 50) settings.BedX = bambuTpl.info.bedX;
    if (bambuTpl.info.bedY >= 50) settings.BedY = bambuTpl.info.bedY;
    if (bambuTpl.info.bedZ >= 50) settings.BedZ = bambuTpl.info.bedZ;
    syncSettingsToUI();
    savePersistedSettings();
    updateButtons();
    if (modelLoaded) requestSlice();
    return;
  }
  const preset = BAMBU_PRINTERS.find((p) => p.value === val && p.bedX);
  if (preset) {
    settings.BambuPrinter = preset.value;
    settings.BedX = preset.bedX;
    settings.BedY = preset.bedY;
    settings.BedZ = preset.bedZ;
    syncSettingsToUI();
    savePersistedSettings();
    updateButtons();
    setStatus('Bambu-Profil aktiv: {0} ({1}×{2}×{3} mm)', [preset.label, preset.bedX, preset.bedY, preset.bedZ], false);
    if (modelLoaded) requestSlice();
    return;
  }
  settings.BambuPrinter = 'none';
  syncSettingsToUI();
  savePersistedSettings();
  updateButtons();
}

function applyBambuPlateSelection(val) {
  if (!settings) return;
  settings.BambuPlate = val;
  syncSettingsToUI();
  savePersistedSettings();
  updateButtons();
}

function applyBambuMaterialSelection(val) {
  if (!settings) return;
  settings.BambuMaterial = val;
  const mat = BAMBU_MATERIALS.find((m) => m.value === val);
  if (mat) {
    if (typeof mat.density === 'number') settings.Density = mat.density;
    if (typeof mat.nozzleT === 'number') settings.NozzleT = mat.nozzleT;
    if (typeof mat.bedT === 'number') settings.BedT = mat.bedT;
    if (typeof mat.flow === 'number') settings.Flow = mat.flow;
  }
  syncSettingsToUI();
  savePersistedSettings();
  updateButtons();
  if (modelLoaded) requestSlice();
}

async function applyBambuTemplateBuffer(bytes, fileName, persist, applyPrinterSettings) {
  const sendCopy = bytes.slice(0);
  const info = await callWorker('loadBambuTemplate', { buffer: sendCopy }, [sendCopy]);
  bambuTpl = { fileName, info };
  if (persist) {
    await saveBambuTemplateToDb(bytes, fileName, info);
  }
  if (applyPrinterSettings && settings) {
    settings.BambuPrinter = 'custom';
    if (info.bedX >= 50) settings.BedX = info.bedX;
    if (info.bedY >= 50) settings.BedY = info.bedY;
    if (info.bedZ >= 50) settings.BedZ = info.bedZ;
    if (info.nozzleDia >= 0.1) settings.NozzleDia = info.nozzleDia;
    if (info.filDia >= 1.0) settings.FilDia = info.filDia;
    if (info.density >= 0.2) settings.Density = info.density;
    if (info.nozzleT >= 140) settings.NozzleT = info.nozzleT;
    if (info.bedT >= 0 && info.bedT <= 150) settings.BedT = info.bedT;
    view3d.setBed(settings.BedX, settings.BedY);
    syncSettingsToUI();
    savePersistedSettings();
  }
  updateButtons();
  return info;
}

async function loadBambuTemplateFile(file) {
  if (!engineReady || busy) return;
  try {
    const buf = await file.arrayBuffer();
    const info = await applyBambuTemplateBuffer(buf, file.name, true, true);
    bambuModal.classList.remove('open');
    setStatus('Bambu-Vorlage aktiv: {0} ({1}×{2}×{3} mm)', [info.printerName, info.bedX, info.bedY, info.bedZ], false);
    if (modelLoaded) requestSlice();
  } catch (err) {
    alert(`${t('Bambu-Vorlage konnte nicht geladen werden:')}\n${err.message || err}`);
  }
}

async function clearBambuTemplate() {
  if (!engineReady) return;
  await callWorker('clearBambuTemplate');
  await clearBambuTemplateFromDb();
  bambuTpl = null;
  if (settings && settings.BambuPrinter === 'custom') {
    settings.BambuPrinter = 'none';
    syncSettingsToUI();
    savePersistedSettings();
  }
  updateButtons();
  setStatus('Bambu-Vorlage entfernt.', [], false);
}

async function saveBambu3mf() {
  const bm = getActiveBambuMode();
  if (bm.mode === 'none' || !lastSlice || !lastSlice.hasGcode || busy) return;
  busy = true;
  updateButtons();
  try {
    let thumb512 = null, thumb128 = null;
    if (typeof view3d.captureThumbnails === 'function') {
      try {
        ({ thumb512, thumb128 } = await view3d.captureThumbnails());
      } catch {
        thumb512 = null; thumb128 = null;
      }
    }
    const transfers = [];
    if (thumb512) transfers.push(thumb512);
    if (thumb128) transfers.push(thumb128);
    const outBuf = bm.mode === 'custom'
      ? await callWorker('exportBambu3mf', {
          modelName: modelName || 'SeamlessSlicer',
          thumb512,
          thumb128,
        }, transfers)
      : await callWorker('exportBambuPreset3mf', {
          printerId: bm.preset.value,
          plateId: settings.BambuPlate || 'textured_pei',
          material: settings.BambuMaterial || 'PLA',
          modelName: modelName || 'SeamlessSlicer',
          thumb512,
          thumb128,
        }, transfers);
    const base = modelName.replace(/\.[^.]+$/, '') || 'model';
    const filename = `${base}_seamless.gcode.3mf`;
    const blob = new Blob([outBuf], { type: 'application/vnd.ms-package.3dmanufacturing-3dmodel+xml' });

    if (window.showSaveFilePicker) {
      try {
        const handle = await window.showSaveFilePicker({
          suggestedName: filename,
          types: [{ description: 'Bambu G-Code 3MF', accept: { 'application/octet-stream': ['.3mf'] } }],
        });
        const writable = await handle.createWritable();
        await writable.write(blob);
        await writable.close();
        setStatus('Gespeichert: {0}', [handle.name || filename], false);
        return;
      } catch (e) {
        if (e && e.name === 'AbortError') return;
      }
    }

    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = filename;
    document.body.appendChild(a);
    a.click();
    a.remove();
    setTimeout(() => URL.revokeObjectURL(url), 5000);
    setStatus('Gespeichert: {0}', [filename], false);
  } catch (err) {
    alert(`${t('Fehler')}: ${err.message || err}`);
  } finally {
    busy = false;
    updateButtons();
  }
}

async function loadSampleById(id) {
  const sample = SAMPLES.find((s) => s.id === id);
  if (!sample || !engineReady || busy) return;
  nextModelLayerPct = sample.initialLayerPct ?? 0.4;
  if (defaultSettings) {
    for (const k of SAMPLE_RESET_KEYS) {
      if (k in defaultSettings) settings[k] = defaultSettings[k];
    }
  }
  if (sample.patch) {
    for (const [k, v] of Object.entries(sample.patch)) {
      if (k in settings) settings[k] = v;
    }
  }
  syncSettingsToUI();
  savePersistedSettings();
  try {
    setStatus('Slicen… {0} %', [0], true);
    const res = await fetch(sample.file);
    if (!res.ok) throw new Error(`HTTP ${res.status}`);
    const buf = await res.arrayBuffer();
    await loadModelBuffer(buf, sample.name);
  } catch (err) {
    setStatus('Laden fehlgeschlagen.', [], false);
    alert(`${t('Modell konnte nicht geladen werden:')}\n${err.message || err}`);
  } finally {
    sampleSelect.value = '';
  }
}

function requestSlice() {
  if (!modelLoaded || !engineReady) return;
  if (sliceTimer) clearTimeout(sliceTimer);
  sliceTimer = setTimeout(() => {
    sliceTimer = null;
    doSlice();
  }, 450);
}

async function doSlice() {
  if (!modelLoaded || !engineReady) return;
  if (busy) {
    pendingSlice = true;
    return;
  }
  busy = true;
  updateButtons();
  setStatus('Slicen… {0} %', [0], true);

  const curSeq = lastModelSeq;
  const settingsSnap = { ...settings };

  try {
    const res = await callWorker('slice', { settings: settingsSnap, english: lang === 'en' });
    const isSameModel = lastSlice && lastSlice.layerCount > 0 && slicedModelSeq === curSeq;
    const keepLayer = currentLayerIdx;

    lastSlice = res;
    slicedModelSeq = curSeq;
    layerCache.clear();

    const maxLayer = Math.max(0, res.layerCount - 1);
    layerSlider.min = '0';
    layerSlider.max = String(maxLayer);
    const nextLayer = isSameModel
      ? Math.min(maxLayer, keepLayer)
      : Math.min(maxLayer, Math.max(0, Math.floor(res.layerCount * nextModelLayerPct)));

    view2d.setContext(
      { bMinX: res.bMinX, bMaxX: res.bMaxX, bMinY: res.bMinY, bMaxY: res.bMaxY },
      { BedX: settingsSnap.BedX, BedY: settingsSnap.BedY, LineW: settingsSnap.WallW, RibW: settingsSnap.RibW },
      !isSameModel
    );

    if (res.vBuf && res.iBuf && res.mesh3d) {
      view3d.setGeometry(
        new Uint8Array(res.vBuf),
        new Uint8Array(res.iBuf),
        res.mesh3d.layerEnd,
        { minX: res.minX, maxX: res.maxX, minY: res.minY, maxY: res.maxY, height: res.height },
        settingsSnap.BedX,
        settingsSnap.BedY,
        !isSameModel
      );
    } else {
      view3d.clear();
    }

    updateTotalsUI();
    updateWarningsUI();
    if (res.stats) {
      setStatus('{0} – {1} Schichten · {2} Rippen je Richtung', [modelName, res.layerCount, res.ribsPerFamily], false);
    } else {
      setStatus(modelName, [], false);
    }

    if (res.layerCount > 0) {
      await selectLayer(nextLayer);
    } else {
      view2d.clear();
      updateLayerLabelUI();
    }
  } catch (err) {
    setStatus('Fehler beim Slicen.', [], false);
    alert(`${t('Fehler beim Slicen.')}\n${err.message || err}`);
  } finally {
    busy = false;
    updateButtons();
    if (pendingSlice) {
      pendingSlice = false;
      requestSlice();
    }
  }
}

// ---- G-code download
async function saveGcode() {
  if (!lastSlice || !lastSlice.hasGcode || busy) return;
  try {
    const gcode = await callWorker('getGcode');
    const base = modelName.replace(/\.[^.]+$/, '') || 'model';
    const filename = `${base}_seamless.gcode`;

    if (window.showSaveFilePicker) {
      try {
        const handle = await window.showSaveFilePicker({
          suggestedName: filename,
          types: [{ description: 'G-Code', accept: { 'text/plain': ['.gcode'] } }],
        });
        const writable = await handle.createWritable();
        await writable.write(gcode);
        await writable.close();
        setStatus('Gespeichert: {0}', [handle.name || filename], false);
        return;
      } catch (e) {
        if (e && e.name === 'AbortError') return;
        // fallback to standard download
      }
    }

    const blob = new Blob([gcode], { type: 'text/plain;charset=utf-8' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = filename;
    document.body.appendChild(a);
    a.click();
    a.remove();
    setTimeout(() => URL.revokeObjectURL(url), 5000);
    setStatus('Gespeichert: {0}', [filename], false);
  } catch (err) {
    alert(`${t('Fehler')}: ${err.message || err}`);
  }
}

// ---- INI Import / Export / Reset
function applyIniText(text) {
  if (!defaultSettings) return;
  const parsed = parseIniInto(text, settings);
  settings = parsed.settings;
  if (parsed.dark !== null) { dark = parsed.dark; applyTheme(); }
  if (parsed.lang !== null) { lang = parsed.lang; localStorage.setItem('ss-lang', lang); }
  if (parsed.collapsed !== null) collapsed = parsed.collapsed;
  syncSettingsToUI();
  refreshLanguageUI();
  savePersistedSettings();
  setStatus('INI geladen.', [], false);
  requestSlice();
}

function exportIni() {
  if (!settings) return;
  const text = settingsToIni(settings, dark, lang, collapsed);
  const blob = new Blob([text], { type: 'text/plain;charset=utf-8' });
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = 'SeamlessSlicer.ini';
  document.body.appendChild(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 5000);
}

// ---- Event Wiring
function bindUIEvents() {
  btnOpen.addEventListener('click', () => fileInput.click());
  fileInput.addEventListener('change', () => {
    const f = fileInput.files?.[0];
    fileInput.value = '';
    if (f) loadFile(f);
  });
  btnSave.addEventListener('click', saveGcode);
  btnSaveBambu.addEventListener('click', saveBambu3mf);
  btnBambu.addEventListener('click', () => bambuModal.classList.add('open'));
  $('btnBambuClose').addEventListener('click', () => bambuModal.classList.remove('open'));
  $('btnBambuCloseX').addEventListener('click', () => bambuModal.classList.remove('open'));
  bambuModal.addEventListener('click', (e) => { if (e.target === bambuModal) bambuModal.classList.remove('open'); });
  btnBambuChoose.addEventListener('click', () => bambuInput.click());
  bambuInput.addEventListener('change', () => {
    const f = bambuInput.files?.[0];
    bambuInput.value = '';
    if (f) loadBambuTemplateFile(f);
  });
  btnBambuClear.addEventListener('click', () => {
    clearBambuTemplate();
  });
  modalBambuPrinter.addEventListener('change', () => applyBambuPrinterSelection(modalBambuPrinter.value));
  modalBambuPlate.addEventListener('change', () => applyBambuPlateSelection(modalBambuPlate.value));
  modalBambuMaterial.addEventListener('change', () => applyBambuMaterialSelection(modalBambuMaterial.value));

  sampleSelect.addEventListener('change', () => {
    if (sampleSelect.value) loadSampleById(sampleSelect.value);
  });

  document.querySelectorAll('[data-sample-id]').forEach((btn) => {
    btn.addEventListener('click', () => loadSampleById(btn.dataset.sampleId));
  });

  // Tabs
  document.querySelectorAll('[data-tab]').forEach((btn) => {
    btn.addEventListener('click', () => {
      const target = btn.dataset.tab;
      document.querySelectorAll('[data-tab]').forEach((b) => b.classList.toggle('active', b === btn));
      document.querySelectorAll('.tab-page').forEach((p) => p.classList.toggle('active', p.id === target));
    });
  });

  startGEl.addEventListener('input', () => {
    if (!settings) return;
    settings.StartG = startGEl.value.replace(/\r\n/g, '\n');
    savePersistedSettings();
    requestSlice();
  });
  endGEl.addEventListener('input', () => {
    if (!settings) return;
    settings.EndG = endGEl.value.replace(/\r\n/g, '\n');
    savePersistedSettings();
    requestSlice();
  });

  $('btnReset').addEventListener('click', () => {
    if (!defaultSettings || !confirm(t('Einstellungen zurücksetzen?'))) return;
    settings = { ...defaultSettings };
    collapsed = new Set(DEFAULT_COLLAPSED);
    syncSettingsToUI();
    savePersistedSettings();
    requestSlice();
  });

  $('btnImportIni').addEventListener('click', () => iniInput.click());
  iniInput.addEventListener('change', async () => {
    const f = iniInput.files?.[0];
    iniInput.value = '';
    if (f) applyIniText(await f.text());
  });
  $('btnExportIni').addEventListener('click', exportIni);

  // Layer slider & steppers
  layerSlider.addEventListener('input', () => selectLayer(Number(layerSlider.value)));
  btnPrevLayer.addEventListener('click', () => selectLayer(currentLayerIdx - 1));
  btnNextLayer.addEventListener('click', () => selectLayer(currentLayerIdx + 1));

  // Theme & language
  $('btnTheme').addEventListener('click', () => {
    dark = !dark;
    applyTheme();
  });
  document.querySelectorAll('[data-lang-btn]').forEach((b) => {
    b.addEventListener('click', () => {
      if (lang === b.dataset.langBtn) return;
      lang = b.dataset.langBtn;
      localStorage.setItem('ss-lang', lang);
      refreshLanguageUI();
    });
  });

  // View modes & 3D presets
  document.querySelectorAll('[data-view-mode]').forEach((b) => {
    b.addEventListener('click', () => applyViewMode(b.dataset.viewMode));
  });
  document.querySelectorAll('[data-preset]').forEach((b) => {
    b.addEventListener('click', () => view3d.setViewPreset(Number(b.dataset.preset)));
  });

  // Mobile sidebar toggle (+ close when tapping views area)
  const btnSidebarToggle = $('btnSidebarToggle');
  btnSidebarToggle.addEventListener('click', () => {
    sidebarEl.classList.toggle('open');
  });
  viewsStage.addEventListener('pointerdown', () => {
    if (sidebarEl.classList.contains('open')) sidebarEl.classList.remove('open');
  });

  // Keyboard shortcuts (Orca-style: Arrows = layers, Shift = x10, 0-6 = 3D view presets)
  window.addEventListener('keydown', (e) => {
    if (e.key === 'Escape' && bambuModal.classList.contains('open')) {
      bambuModal.classList.remove('open');
      return;
    }
    const tag = (document.activeElement?.tagName || '').toUpperCase();
    if (tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT') return;

    if (['ArrowUp', 'ArrowRight', 'ArrowDown', 'ArrowLeft'].includes(e.key)) {
      if (!lastSlice || lastSlice.layerCount === 0) return;
      e.preventDefault();
      let d = (e.key === 'ArrowUp' || e.key === 'ArrowRight') ? 1 : -1;
      if (e.shiftKey) d *= 10;
      selectLayer(currentLayerIdx + d);
      return;
    }

    if (!e.ctrlKey && !e.altKey && !e.metaKey && e.key >= '0' && e.key <= '6') {
      e.preventDefault();
      view3d.setViewPreset(Number(e.key));
    }
  });

  // Global drag & drop
  let dragDepth = 0;
  window.addEventListener('dragenter', (e) => {
    if (!e.dataTransfer?.types?.includes('Files')) return;
    e.preventDefault();
    dragDepth++;
    dropOverlay.classList.add('active');
  });
  window.addEventListener('dragover', (e) => {
    if (!e.dataTransfer?.types?.includes('Files')) return;
    e.preventDefault();
    e.dataTransfer.dropEffect = 'copy';
  });
  window.addEventListener('dragleave', () => {
    dragDepth = Math.max(0, dragDepth - 1);
    if (dragDepth === 0) dropOverlay.classList.remove('active');
  });
  window.addEventListener('drop', (e) => {
    e.preventDefault();
    dragDepth = 0;
    dropOverlay.classList.remove('active');
    const f = e.dataTransfer?.files?.[0];
    if (f) loadFile(f);
  });

  // Resize observer (views + dynamic topbar height for mobile drawer)
  const topbarEl = document.querySelector('.topbar');
  const syncTopbarH = () => {
    if (topbarEl) root.style.setProperty('--topbar-h', `${Math.ceil(topbarEl.getBoundingClientRect().height)}px`);
  };
  syncTopbarH();
  const ro = new ResizeObserver(() => {
    syncTopbarH();
    view2d.resize();
    view3d.resize();
  });
  ro.observe(viewsStage);
  if (topbarEl) ro.observe(topbarEl);
}

// ---- Boot
async function boot() {
  applyTheme();
  applyViewMode(viewMode);
  bindUIEvents();
  updateButtons();
  refreshLanguageUI();

  initWorker();
  try {
    const { defaults, translations } = await callWorker('init');
    dictEn = { ...translations, ...WEB_L10N_EN };
    defaultSettings = {
      ...defaults,
      BambuPrinter: 'none',
      BambuPlate: 'textured_pei',
      BambuMaterial: 'PLA',
    };
    loadPersistedSettings();
    buildSettingsUI();
    view3d.setBed(settings.BedX, settings.BedY);
    engineReady = true;
    const savedTpl = await loadBambuTemplateFromDb();
    if (savedTpl && savedTpl.bytes) {
      try {
        await applyBambuTemplateBuffer(savedTpl.bytes, savedTpl.fileName || 'template.gcode.3mf', false, false);
        if (!settings.BambuPrinter || settings.BambuPrinter === 'none') {
          settings.BambuPrinter = 'custom';
          syncSettingsToUI();
          savePersistedSettings();
        }
      } catch {
        await clearBambuTemplateFromDb();
      }
    } else if (settings.BambuPrinter === 'custom') {
      settings.BambuPrinter = 'none';
      syncSettingsToUI();
    }
    setStatus('Bereit – STL- oder STEP-Datei hierher ziehen, öffnen oder Beispielmodell wählen.', [], false);
    updateButtons();
    refreshLanguageUI();
  } catch (err) {
    setStatus('Laden fehlgeschlagen.', [], false);
    console.error('Failed to boot WASM engine:', err);
  }
}

boot();
