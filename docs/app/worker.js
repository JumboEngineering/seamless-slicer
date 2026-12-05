// Web Worker hosting the .NET 10 WebAssembly Seamless Slicer core + lazy-loaded STEP converter (occt-import-js)

// Tell .NET 10 dotnet.js this is a standalone sidecar Web Worker, not a Mono pthread child worker.
globalThis.dotnetSidecar = true;

let bridge = null;
let occtInstance = null;
let lastProgressAt = 0;

async function initDotNet() {
  const { dotnet } = await import('../_framework/dotnet.js?v=8');
  const runtime = await dotnet
    .withDiagnosticTracing(false)
    .create();

  runtime.setModuleImports('progress.js', {
    onProgress: (pct) => {
      const now = performance.now();
      if (pct >= 100 || pct <= 0 || now - lastProgressAt >= 40) {
        lastProgressAt = now;
        self.postMessage({ type: 'progress', pct });
      }
    },
  });

  const cfg = runtime.getConfig();
  const exports = await runtime.getAssemblyExports(cfg.mainAssemblyName);
  bridge = exports.SeamlessSlicer.Wasm.SlicerBridge;

  const defaults = JSON.parse(bridge.GetDefaultSettingsJson());
  const translations = JSON.parse(bridge.GetTranslationsJson());
  return { defaults, translations };
}

async function loadOcct() {
  if (occtInstance) return occtInstance;
  self.postMessage({ type: 'stepStatus', stage: 'loading' });
  const base = 'https://cdn.jsdelivr.net/npm/occt-import-js@0.0.23/dist/';
  const res = await fetch(base + 'occt-import-js.js');
  if (!res.ok) throw new Error(`HTTP ${res.status} loading occt-import-js`);
  const code = await res.text();
  const mod = { exports: {} };
  const factory = new Function(
    'module',
    'exports',
    `${code}\nreturn (typeof occtimportjs !== "undefined") ? occtimportjs : (module.exports && module.exports.default ? module.exports.default : module.exports);`
  )(mod, mod.exports);
  occtInstance = await factory({
    locateFile: (name) => base + name,
  });
  return occtInstance;
}

function occtResultToFloat32(result) {
  if (!result || !result.success || !Array.isArray(result.meshes) || result.meshes.length === 0) {
    return null;
  }
  let totalTris = 0;
  for (const m of result.meshes) {
    const pos = m?.attributes?.position?.array;
    if (!pos || pos.length < 9) continue;
    const idx = m?.index?.array;
    totalTris += idx ? Math.floor(idx.length / 3) : Math.floor(pos.length / 9);
  }
  if (totalTris === 0) return null;

  const xyz = new Float32Array(totalTris * 9);
  let out = 0;
  for (const m of result.meshes) {
    const pos = m?.attributes?.position?.array;
    if (!pos || pos.length < 9) continue;
    const idx = m?.index?.array;
    if (idx) {
      const tris = Math.floor(idx.length / 3);
      for (let t = 0; t < tris; t++) {
        const a = idx[t * 3] * 3;
        const b = idx[t * 3 + 1] * 3;
        const c = idx[t * 3 + 2] * 3;
        xyz[out++] = pos[a];     xyz[out++] = pos[a + 1]; xyz[out++] = pos[a + 2];
        xyz[out++] = pos[b];     xyz[out++] = pos[b + 1]; xyz[out++] = pos[b + 2];
        xyz[out++] = pos[c];     xyz[out++] = pos[c + 1]; xyz[out++] = pos[c + 2];
      }
    } else {
      const n = Math.floor(pos.length / 9) * 9;
      for (let i = 0; i < n; i++) xyz[out++] = pos[i];
    }
  }
  return xyz;
}

self.onmessage = async (ev) => {
  const msg = ev.data;
  const { id, cmd } = msg;
  try {
    if (cmd === 'init') {
      const data = await initDotNet();
      self.postMessage({ id, ok: true, data });
      return;
    }
    if (!bridge) throw new Error('WASM engine not initialized');

    if (cmd === 'loadStl') {
      const u8 = new Uint8Array(msg.buffer);
      const res = JSON.parse(bridge.LoadStl(u8, !!msg.english));
      if (!res.ok) throw new Error(res.error || 'STL load failed');
      self.postMessage({ id, ok: true, data: res });
      return;
    }

    if (cmd === 'loadStep') {
      const occt = await loadOcct();
      self.postMessage({ type: 'stepStatus', stage: 'converting' });
      const u8 = new Uint8Array(msg.buffer);
      const stepRes = occt.ReadStepFile(u8, {
        linearUnit: 'millimeter',
        linearDeflectionType: 'absolute_value',
        linearDeflection: 0.05,
        angularDeflection: 0.15,
      });
      const xyz = occtResultToFloat32(stepRes);
      if (!xyz) throw new Error(msg.english ? 'Could not parse STEP file.' : 'STEP-Datei konnte nicht eingelesen werden.');
      const res = JSON.parse(bridge.LoadTriangles(new Uint8Array(xyz.buffer), !!msg.english));
      if (!res.ok) throw new Error(res.error || 'STEP load failed');
      self.postMessage({ id, ok: true, data: res });
      return;
    }

    if (cmd === 'slice') {
      lastProgressAt = 0;
      const res = JSON.parse(bridge.Slice(JSON.stringify(msg.settings), !!msg.english));
      if (!res.ok) throw new Error(res.error || 'Slice failed');

      let vBuf = null;
      let iBuf = null;
      const transfers = [];
      if (res.mesh3d && res.mesh3d.vCount > 0 && res.mesh3d.iCount > 0) {
        const vArr = bridge.GetMesh3DVertices();
        const iArr = bridge.GetMesh3DIndices();
        // Copy into owned ArrayBuffers so transferring never detaches WASM memory
        const vCopy = new Uint8Array(vArr.byteLength);
        vCopy.set(vArr);
        const iCopy = new Uint8Array(iArr.byteLength);
        iCopy.set(iArr);
        vBuf = vCopy.buffer;
        iBuf = iCopy.buffer;
        transfers.push(vBuf, iBuf);
      }

      self.postMessage({ id, ok: true, data: { ...res, vBuf, iBuf } }, transfers);
      return;
    }

    if (cmd === 'getLayer2D') {
      const json = bridge.GetLayer2DJson(msg.index | 0);
      self.postMessage({ id, ok: true, data: JSON.parse(json) });
      return;
    }

    if (cmd === 'getWarnings') {
      const json = bridge.GetWarningsJson(!!msg.english);
      self.postMessage({ id, ok: true, data: JSON.parse(json) });
      return;
    }

    if (cmd === 'getGcode') {
      const gcode = bridge.GetGcode();
      self.postMessage({ id, ok: true, data: gcode });
      return;
    }

    if (cmd === 'loadBambuTemplate') {
      const u8 = new Uint8Array(msg.buffer);
      const res = JSON.parse(bridge.LoadBambuTemplate(u8));
      if (!res.ok) throw new Error(res.error || 'Bambu template load failed');
      self.postMessage({ id, ok: true, data: res });
      return;
    }

    if (cmd === 'clearBambuTemplate') {
      bridge.ClearBambuTemplate();
      self.postMessage({ id, ok: true, data: true });
      return;
    }

    if (cmd === 'exportBambu3mf') {
      const t512 = msg.thumb512 ? new Uint8Array(msg.thumb512) : new Uint8Array(0);
      const t128 = msg.thumb128 ? new Uint8Array(msg.thumb128) : new Uint8Array(0);
      const arr = bridge.ExportBambu3mf(msg.modelName || 'SeamlessSlicer', t512, t128);
      if (!arr || arr.byteLength === 0) throw new Error('Could not build .gcode.3mf');
      const copy = new Uint8Array(arr.byteLength);
      copy.set(arr);
      self.postMessage({ id, ok: true, data: copy.buffer }, [copy.buffer]);
      return;
    }

    if (cmd === 'exportBambuPreset3mf') {
      const t512 = msg.thumb512 ? new Uint8Array(msg.thumb512) : new Uint8Array(0);
      const t128 = msg.thumb128 ? new Uint8Array(msg.thumb128) : new Uint8Array(0);
      const arr = bridge.ExportBambuPreset3mf(
        msg.printerId || 'p1s',
        msg.plateId || 'textured_pei',
        msg.material || 'PLA',
        msg.modelName || 'SeamlessSlicer',
        t512,
        t128
      );
      if (!arr || arr.byteLength === 0) throw new Error('Could not build preset .gcode.3mf');
      const copy = new Uint8Array(arr.byteLength);
      copy.set(arr);
      self.postMessage({ id, ok: true, data: copy.buffer }, [copy.buffer]);
      return;
    }

    throw new Error(`Unknown worker command: ${cmd}`);
  } catch (err) {
    self.postMessage({ id, ok: false, error: err?.message || String(err) });
  }
};
