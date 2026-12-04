// 3D Toolpath View (WebGL2) – faithful port of src/GcodeView.cs
// Real bead cross-sections in LineW x LayerH, Prusa/Orca 2-light camera-space shading,
// orthographic camera, bed plate with 1/10mm grid, keys 0-6, instant layer clipping via LayerEnd[].

const ISO_PITCH = 0.61548; // 35.264 deg

const MODEL_VS = `#version 300 es
precision highp float;
layout(location = 0) in vec3 a_pos;
layout(location = 1) in vec3 a_norm;
layout(location = 2) in vec4 a_col;

uniform mat4 u_mvp;
uniform mat3 u_normMat;

out vec3 v_norm;
out vec4 v_col;

void main() {
  gl_Position = u_mvp * vec4(a_pos, 1.0);
  v_norm = normalize(u_normMat * a_norm);
  v_col = a_col;
}
`;

const MODEL_FS = `#version 300 es
precision highp float;
in vec3 v_norm;
in vec4 v_col;
out vec4 outColor;

void main() {
  vec3 N = normalize(v_norm);
  if (!gl_FrontFacing) N = -N;
  vec3 V = vec3(0.0, 0.0, 1.0);

  // Camera-space lights matching GcodeView.cs (PrusaSlicer / OrcaSlicer)
  vec3 L0 = normalize(vec3(-0.4575, 0.4575, 0.7625));
  vec3 L1 = normalize(vec3(0.6985, 0.1397, 0.6985));

  float d0 = max(dot(N, L0), 0.0);
  float d1 = max(dot(N, L1), 0.0);
  vec3 H0 = normalize(L0 + V);
  float spec0 = d0 > 0.0 ? pow(max(dot(N, H0), 0.0), 20.0) * 0.12 : 0.0;

  vec3 color = v_col.rgb * (0.42 + 0.60 * d0 + 0.30 * d1) + vec3(spec0);
  outColor = vec4(clamp(color, 0.0, 1.0), 1.0);
}
`;

const FLAT_VS = `#version 300 es
precision highp float;
layout(location = 0) in vec3 a_pos;
uniform mat4 u_mvp;
void main() {
  gl_Position = u_mvp * vec4(a_pos, 1.0);
}
`;

const FLAT_FS = `#version 300 es
precision highp float;
uniform vec4 u_color;
out vec4 outColor;
void main() {
  outColor = u_color;
}
`;

function compileProgram(gl, vsSrc, fsSrc) {
  const compile = (type, src) => {
    const s = gl.createShader(type);
    gl.shaderSource(s, src);
    gl.compileShader(s);
    if (!gl.getShaderParameter(s, gl.COMPILE_STATUS)) {
      throw new Error(gl.getShaderInfoLog(s) || 'Shader compile failed');
    }
    return s;
  };
  const vs = compile(gl.VERTEX_SHADER, vsSrc);
  const fs = compile(gl.FRAGMENT_SHADER, fsSrc);
  const p = gl.createProgram();
  gl.attachShader(p, vs);
  gl.attachShader(p, fs);
  gl.linkProgram(p);
  if (!gl.getProgramParameter(p, gl.LINK_STATUS)) {
    throw new Error(gl.getProgramInfoLog(p) || 'Program link failed');
  }
  gl.deleteShader(vs);
  gl.deleteShader(fs);
  return p;
}

function mulMat4(a, b) {
  const out = new Float32Array(16);
  for (let c = 0; c < 4; c++) {
    for (let r = 0; r < 4; r++) {
      out[c * 4 + r] =
        a[0 * 4 + r] * b[c * 4 + 0] +
        a[1 * 4 + r] * b[c * 4 + 1] +
        a[2 * 4 + r] * b[c * 4 + 2] +
        a[3 * 4 + r] * b[c * 4 + 3];
    }
  }
  return out;
}

function orthoMat4(l, r, b, t, n, f) {
  const out = new Float32Array(16);
  out[0] = 2 / (r - l);
  out[5] = 2 / (t - b);
  out[10] = -2 / (f - n);
  out[12] = -(r + l) / (r - l);
  out[13] = -(t + b) / (t - b);
  out[14] = -(f + n) / (f - n);
  out[15] = 1;
  return out;
}

function parseHexRgba(hex, alpha = 1) {
  const h = hex.replace('#', '');
  const n = parseInt(h, 16);
  return [((n >> 16) & 255) / 255, ((n >> 8) & 255) / 255, (n & 255) / 255, alpha];
}

export class GcodeView3D {
  constructor(canvas, getTheme) {
    this.cv = canvas;
    this.getTheme = getTheme;
    this.gl = canvas.getContext('webgl2', { antialias: true, alpha: false, preserveDrawingBuffer: false });
    this.glOk = !!this.gl;

    this.bedX = 300;
    this.bedY = 300;
    this.tcx = 150;
    this.tcy = 150;
    this.tcz = 0;
    this.rad = 180;

    this.yaw = Math.PI / 4;
    this.pitch = ISO_PITCH;
    this.zoom = 1;
    this.panX = 0;
    this.panY = 0;

    this.layerEnd = [];
    this.showLayer = 0;
    this.hasModel = false;

    this._bedCacheKey = '';
    this._bedQuadBuf = null;
    this._bedBorderBuf = null;
    this._bedCoarseBuf = null;
    this._bedCoarseCount = 0;
    this._bedFineBuf = null;
    this._bedFineCount = 0;

    this._drag = null;
    this._pointers = new Map();
    this._pinchDist = 0;

    if (this.glOk) this._initGL();
    this._bindEvents();
    this.resize();
  }

  _initGL() {
    const gl = this.gl;
    this.modelProg = compileProgram(gl, MODEL_VS, MODEL_FS);
    this.flatProg = compileProgram(gl, FLAT_VS, FLAT_FS);

    this.uModelMvp = gl.getUniformLocation(this.modelProg, 'u_mvp');
    this.uModelNorm = gl.getUniformLocation(this.modelProg, 'u_normMat');
    this.uFlatMvp = gl.getUniformLocation(this.flatProg, 'u_mvp');
    this.uFlatColor = gl.getUniformLocation(this.flatProg, 'u_color');

    this.modelVao = gl.createVertexArray();
    this.vbo = gl.createBuffer();
    this.ebo = gl.createBuffer();

    gl.bindVertexArray(this.modelVao);
    gl.bindBuffer(gl.ARRAY_BUFFER, this.vbo);
    gl.enableVertexAttribArray(0);
    gl.vertexAttribPointer(0, 3, gl.FLOAT, false, 20, 0);
    gl.enableVertexAttribArray(1);
    gl.vertexAttribPointer(1, 3, gl.BYTE, true, 20, 12);
    gl.enableVertexAttribArray(2);
    gl.vertexAttribPointer(2, 4, gl.UNSIGNED_BYTE, true, 20, 16);
    gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, this.ebo);
    gl.bindVertexArray(null);

    this.flatVao = gl.createVertexArray();
    this._bedQuadBuf = gl.createBuffer();
    this._bedBorderBuf = gl.createBuffer();
    this._bedCoarseBuf = gl.createBuffer();
    this._bedFineBuf = gl.createBuffer();

    gl.enable(gl.DEPTH_TEST);
    gl.depthFunc(gl.LEQUAL);
    this._rebuildBedBuffers();
  }

  _rebuildBedBuffers() {
    if (!this.glOk) return;
    const key = `${this.bedX}x${this.bedY}`;
    if (key === this._bedCacheKey) return;
    this._bedCacheKey = key;

    const gl = this.gl;
    const bx = this.bedX, by = this.bedY;

    gl.bindBuffer(gl.ARRAY_BUFFER, this._bedQuadBuf);
    gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([
      0, 0, 0,  bx, 0, 0,  bx, by, 0,
      0, 0, 0,  bx, by, 0,  0, by, 0,
    ]), gl.STATIC_DRAW);

    gl.bindBuffer(gl.ARRAY_BUFFER, this._bedBorderBuf);
    gl.bufferData(gl.ARRAY_BUFFER, new Float32Array([
      0, 0, 0,  bx, 0, 0,  bx, by, 0,  0, by, 0,
    ]), gl.STATIC_DRAW);

    const nmax = Math.ceil(Math.max(bx, by));
    const coarse = [];
    for (let i = 10; i < nmax; i += 10) {
      if (i < bx) coarse.push(i, 0, 0, i, by, 0);
      if (i < by) coarse.push(0, i, 0, bx, i, 0);
    }
    this._bedCoarseCount = coarse.length / 3;
    gl.bindBuffer(gl.ARRAY_BUFFER, this._bedCoarseBuf);
    gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(coarse), gl.STATIC_DRAW);

    const fine = [];
    for (let i = 1; i < nmax; i++) {
      if (i % 10 === 0) continue;
      if (i < bx) fine.push(i, 0, 0, i, by, 0);
      if (i < by) fine.push(0, i, 0, bx, i, 0);
    }
    this._bedFineCount = fine.length / 3;
    gl.bindBuffer(gl.ARRAY_BUFFER, this._bedFineBuf);
    gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(fine), gl.STATIC_DRAW);
  }

  _bindEvents() {
    const cv = this.cv;
    cv.addEventListener('contextmenu', (e) => e.preventDefault());

    cv.addEventListener('pointerdown', (e) => {
      cv.focus();
      cv.setPointerCapture(e.pointerId);
      this._pointers.set(e.pointerId, { x: e.clientX, y: e.clientY });

      if (this._pointers.size === 2) {
        const pts = Array.from(this._pointers.values());
        this._pinchDist = Math.hypot(pts[0].x - pts[1].x, pts[0].y - pts[1].y);
        this._drag = null;
        return;
      }

      const mode = (e.button === 2 || e.button === 1 || e.shiftKey) ? 'pan' : 'rot';
      this._drag = {
        id: e.pointerId, mode,
        x: e.clientX, y: e.clientY,
        yaw: this.yaw, pitch: this.pitch,
        panX: this.panX, panY: this.panY,
      };
    });

    cv.addEventListener('pointermove', (e) => {
      if (this._pointers.has(e.pointerId)) {
        this._pointers.set(e.pointerId, { x: e.clientX, y: e.clientY });
      }
      if (this._pointers.size === 2) {
        const pts = Array.from(this._pointers.values());
        const d = Math.hypot(pts[0].x - pts[1].x, pts[0].y - pts[1].y);
        if (this._pinchDist > 4) {
          const r = cv.getBoundingClientRect();
          const cx = (pts[0].x + pts[1].x) / 2 - r.left;
          const cy = (pts[0].y + pts[1].y) / 2 - r.top;
          this._zoomAt(cx, cy, d / this._pinchDist);
          this.render();
        }
        this._pinchDist = d;
        return;
      }

      if (!this._drag || this._drag.id !== e.pointerId) return;
      const dx = e.clientX - this._drag.x;
      const dy = e.clientY - this._drag.y;
      if (this._drag.mode === 'pan') {
        this.panX = this._drag.panX + dx;
        this.panY = this._drag.panY + dy;
      } else {
        this.yaw = this._drag.yaw + dx * 0.01;
        this.pitch = Math.max(-1.55, Math.min(1.55, this._drag.pitch + dy * 0.01));
      }
      this.render();
    });

    const endPtr = (e) => {
      this._pointers.delete(e.pointerId);
      if (this._drag && this._drag.id === e.pointerId) this._drag = null;
      if (this._pointers.size < 2) this._pinchDist = 0;
    };
    cv.addEventListener('pointerup', endPtr);
    cv.addEventListener('pointercancel', endPtr);

    cv.addEventListener('wheel', (e) => {
      e.preventDefault();
      const r = cv.getBoundingClientRect();
      const mx = e.clientX - r.left;
      const my = e.clientY - r.top;
      const factor = Math.pow(1.15, -e.deltaY / 120);
      this._zoomAt(mx, my, factor);
      this.render();
    }, { passive: false });

    cv.addEventListener('dblclick', () => this.resetView());
  }

  _zoomAt(mx, my, factor) {
    const W = this.cv.clientWidth || 1;
    const H = this.cv.clientHeight || 1;
    const nz = Math.max(0.2, Math.min(80, this.zoom * factor));
    const f = nz / this.zoom;
    const cxs = W / 2 + this.panX;
    const cys = H / 2 + this.panY;
    this.panX = mx - W / 2 - (mx - cxs) * f;
    this.panY = my - H / 2 - (my - cys) * f;
    this.zoom = nz;
  }

  setViewPreset(k) {
    const hp = Math.PI / 2;
    switch (k) {
      case 0: this.yaw = Math.PI / 4; this.pitch = ISO_PITCH; break;
      case 1: this.yaw = 0; this.pitch = hp; break;
      case 2: this.yaw = 0; this.pitch = -hp; break;
      case 3: this.yaw = 0; this.pitch = 0; break;
      case 4: this.yaw = Math.PI; this.pitch = 0; break;
      case 5: this.yaw = hp; this.pitch = 0; break;
      case 6: this.yaw = -hp; this.pitch = 0; break;
      default: return;
    }
    this.zoom = 1;
    this.panX = 0;
    this.panY = 0;
    this.render();
  }

  resetView() {
    this.setViewPreset(0);
  }

  setBed(bx, by) {
    this.bedX = bx;
    this.bedY = by;
    if (!this.hasModel) {
      this.tcx = bx / 2;
      this.tcy = by / 2;
      this.tcz = 0;
      this.rad = Math.max(bx, by) * 0.6;
    }
    this._rebuildBedBuffers();
    this.render();
  }

  setGeometry(vBytes, iBytes, layerEnd, bounds, bedX, bedY, newModel) {
    this.bedX = bedX;
    this.bedY = bedY;
    this._rebuildBedBuffers();

    if (!vBytes || !iBytes || !layerEnd || layerEnd.length === 0) {
      this.clear();
      return;
    }

    this.tcx = (bounds.minX + bounds.maxX) / 2;
    this.tcy = (bounds.minY + bounds.maxY) / 2;
    this.tcz = bounds.height / 2;
    this.rad = Math.max(1, Math.max(bounds.maxX - bounds.minX, bounds.maxY - bounds.minY, bounds.height) * 0.75);
    this.layerEnd = layerEnd;
    this.hasModel = true;

    if (this.glOk) {
      const gl = this.gl;
      gl.bindBuffer(gl.ARRAY_BUFFER, this.vbo);
      gl.bufferData(gl.ARRAY_BUFFER, vBytes, gl.STATIC_DRAW);
      gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, this.ebo);
      gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, iBytes, gl.STATIC_DRAW);
    }

    if (newModel) this.resetView();
    else this.render();
  }

  clear() {
    this.hasModel = false;
    this.layerEnd = [];
    this.tcx = this.bedX / 2;
    this.tcy = this.bedY / 2;
    this.tcz = 0;
    this.rad = Math.max(this.bedX, this.bedY) * 0.6;
    this.render();
  }

  setShowLayer(idx) {
    this.showLayer = idx;
    this.render();
  }

  resize() {
    const r = this.cv.getBoundingClientRect();
    if (r.width < 2 || r.height < 2) return;
    const dpr = window.devicePixelRatio || 1;
    this.cv.width = Math.max(1, Math.round(r.width * dpr));
    this.cv.height = Math.max(1, Math.round(r.height * dpr));
    this.render();
  }

  _viewMatrix(sc) {
    const ca = Math.cos(this.yaw), sa = Math.sin(this.yaw);
    const cb = Math.cos(this.pitch), sb = Math.sin(this.pitch);
    const r00 = ca, r01 = -sa, r02 = 0;
    const r10 = sa * sb, r11 = ca * sb, r12 = cb;
    const r20 = -sa * cb, r21 = -ca * cb, r22 = sb;
    const tx = -(r00 * this.tcx + r01 * this.tcy + r02 * this.tcz) + this.panX / sc;
    const ty = -(r10 * this.tcx + r11 * this.tcy + r12 * this.tcz) - this.panY / sc;
    const tz = -(r20 * this.tcx + r21 * this.tcy + r22 * this.tcz);
    const view = new Float32Array([
      r00, r10, r20, 0,
      r01, r11, r21, 0,
      r02, r12, r22, 0,
      tx,  ty,  tz,  1,
    ]);
    const normMat = new Float32Array([
      r00, r10, r20,
      r01, r11, r21,
      r02, r12, r22,
    ]);
    return { view, normMat };
  }

  render() {
    if (!this.glOk) return;
    const gl = this.gl;
    const W = Math.max(1, this.cv.clientWidth);
    const H = Math.max(1, this.cv.clientHeight);
    const th = this.getTheme();

    gl.viewport(0, 0, this.cv.width, this.cv.height);
    const bg = parseHexRgba(th.view, 1);
    gl.clearColor(bg[0], bg[1], bg[2], 1);
    gl.clear(gl.COLOR_BUFFER_BIT | gl.DEPTH_BUFFER_BIT);

    const sc = Math.min(W, H) / (2 * this.rad) * this.zoom;
    const D = 4 * (Math.max(this.bedX, this.bedY) + this.rad) + 100;
    const proj = orthoMat4(-W / (2 * sc), W / (2 * sc), -H / (2 * sc), H / (2 * sc), -D, D);
    const { view, normMat } = this._viewMatrix(sc);
    const mvp = mulMat4(proj, view);

    const below = this.pitch < -0.01;
    if (!below) this._drawBed(mvp, sc, th, false);
    this._drawModel(mvp, normMat);
    if (below) this._drawBed(mvp, sc, th, true);
  }

  async captureThumbnails() {
    if (!this.glOk || !this.hasModel || this.cv.width < 4 || this.cv.height < 4) {
      return { thumb512: null, thumb128: null };
    }
    const savedLayer = this.showLayer;
    const savedYaw = this.yaw;
    const savedPitch = this.pitch;
    const savedZoom = this.zoom;
    const savedPanX = this.panX;
    const savedPanY = this.panY;
    try {
      this.showLayer = Math.max(0, this.layerEnd.length - 1);
      this.yaw = Math.PI / 4;
      this.pitch = ISO_PITCH;
      this.zoom = 1.05;
      this.panX = 0;
      this.panY = 0;
      this.render();
      this.gl.finish();

      const snap = (size) => new Promise((resolve) => {
        const c = document.createElement('canvas');
        c.width = size;
        c.height = size;
        const ctx = c.getContext('2d');
        const sw = this.cv.width, sh = this.cv.height;
        const side = Math.min(sw, sh);
        const sx = (sw - side) / 2;
        const sy = (sh - side) / 2;
        ctx.drawImage(this.cv, sx, sy, side, side, 0, 0, size, size);
        c.toBlob((blob) => {
          if (!blob) { resolve(null); return; }
          blob.arrayBuffer().then(resolve).catch(() => resolve(null));
        }, 'image/png');
      });

      const [thumb512, thumb128] = await Promise.all([snap(512), snap(128)]);
      return { thumb512, thumb128 };
    } catch {
      return { thumb512: null, thumb128: null };
    } finally {
      this.showLayer = savedLayer;
      this.yaw = savedYaw;
      this.pitch = savedPitch;
      this.zoom = savedZoom;
      this.panX = savedPanX;
      this.panY = savedPanY;
      this.render();
    }
  }

  _drawFlat(buf, mode, count, color) {
    const gl = this.gl;
    gl.uniform4fv(this.uFlatColor, color);
    gl.bindBuffer(gl.ARRAY_BUFFER, buf);
    gl.enableVertexAttribArray(0);
    gl.vertexAttribPointer(0, 3, gl.FLOAT, false, 0, 0);
    gl.drawArrays(mode, 0, count);
  }

  _drawBed(mvp, sc, th, translucent) {
    const gl = this.gl;
    const alpha = translucent ? 90 / 255 : 1;
    gl.useProgram(this.flatProg);
    gl.uniformMatrix4fv(this.uFlatMvp, false, mvp);
    gl.bindVertexArray(this.flatVao);

    if (translucent) {
      gl.enable(gl.BLEND);
      gl.blendFunc(gl.SRC_ALPHA, gl.ONE_MINUS_SRC_ALPHA);
      gl.depthMask(false);
    }

    gl.enable(gl.POLYGON_OFFSET_FILL);
    gl.polygonOffset(1.0, 4.0);
    this._drawFlat(this._bedQuadBuf, gl.TRIANGLES, 6, parseHexRgba(th.plate, alpha));
    gl.disable(gl.POLYGON_OFFSET_FILL);

    const px = sc * Math.max(0.2, Math.abs(Math.sin(this.pitch)));
    if (px >= 4 && this._bedFineCount > 0) {
      this._drawFlat(this._bedFineBuf, gl.LINES, this._bedFineCount, parseHexRgba(th.gridFine, alpha));
    }
    if (this._bedCoarseCount > 0) {
      this._drawFlat(this._bedCoarseBuf, gl.LINES, this._bedCoarseCount, parseHexRgba(th.gridCoarse, alpha));
    }
    this._drawFlat(this._bedBorderBuf, gl.LINE_LOOP, 4, parseHexRgba(th.gridBorder, alpha));

    gl.bindVertexArray(null);
    if (translucent) {
      gl.disable(gl.BLEND);
      gl.depthMask(true);
    }
  }

  _drawModel(mvp, normMat) {
    if (!this.hasModel || this.layerEnd.length === 0) return;
    const li = Math.max(0, Math.min(this.showLayer, this.layerEnd.length - 1));
    const count = this.layerEnd[li];
    if (count <= 0) return;

    const gl = this.gl;
    gl.useProgram(this.modelProg);
    gl.uniformMatrix4fv(this.uModelMvp, false, mvp);
    gl.uniformMatrix3fv(this.uModelNorm, false, normMat);
    gl.bindVertexArray(this.modelVao);
    gl.drawElements(gl.TRIANGLE_STRIP, count, gl.UNSIGNED_INT, 0);
    gl.bindVertexArray(null);
  }
}
