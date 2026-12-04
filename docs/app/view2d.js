// 2D Layer View (HTML5 Canvas) – matches MainForm.PaintLayer + interactive zoom/pan

const KIND_COLOR = {
  0: 'rgba(215, 35, 35, 0.88)',   // Wall
  1: 'rgba(222, 168, 0, 0.88)',   // Rib
  2: 'rgba(60, 160, 90, 0.88)',   // Infill / bottom / top
  3: 'rgba(60, 120, 215, 0.94)',  // Brim
  4: 'rgba(255, 200, 90, 0.92)',  // Sacrificial bridge
};

export class LayerView2D {
  constructor(canvas, getTheme, translate) {
    this.cv = canvas;
    this.ctx = canvas.getContext('2d');
    this.getTheme = getTheme;
    this.t = translate;

    this.layer = null;
    this.bounds = null; // { bMinX, bMaxX, bMinY, bMaxY }
    this.settings = { BedX: 300, BedY: 300, LineW: 0.6, RibW: 0.4 };

    this.W = 1;
    this.H = 1;
    this.sc = 1;
    this.sc0 = 1;
    this.tx = 0;
    this.ty = 0;
    this.hasCustomView = false;

    this._drag = null;
    this._bindEvents();
    this.resize();
  }

  _bindEvents() {
    const cv = this.cv;
    cv.addEventListener('wheel', (e) => {
      if (!this.bounds) return;
      e.preventDefault();
      const r = cv.getBoundingClientRect();
      const mx = e.clientX - r.left;
      const my = e.clientY - r.top;
      const factor = Math.pow(1.15, -e.deltaY / 120);
      this._zoomAt(mx, my, factor);
      this.draw();
    }, { passive: false });

    cv.addEventListener('pointerdown', (e) => {
      if (e.button !== 0 && e.button !== 1 && e.button !== 2) return;
      cv.focus();
      cv.setPointerCapture(e.pointerId);
      this._drag = { id: e.pointerId, x: e.clientX, y: e.clientY, tx: this.tx, ty: this.ty };
    });

    cv.addEventListener('pointermove', (e) => {
      if (!this._drag || this._drag.id !== e.pointerId) return;
      this.tx = this._drag.tx + (e.clientX - this._drag.x);
      this.ty = this._drag.ty + (e.clientY - this._drag.y);
      this.hasCustomView = true;
      this.draw();
    });

    const endDrag = (e) => {
      if (this._drag && this._drag.id === e.pointerId) this._drag = null;
    };
    cv.addEventListener('pointerup', endDrag);
    cv.addEventListener('pointercancel', endDrag);
    cv.addEventListener('contextmenu', (e) => e.preventDefault());
    cv.addEventListener('dblclick', () => {
      this.fit();
      this.draw();
    });
  }

  resize() {
    const r = this.cv.getBoundingClientRect();
    if (r.width < 2 || r.height < 2) return;
    const dpr = window.devicePixelRatio || 1;
    const prevW = this.W;
    const prevH = this.H;
    this.W = Math.max(1, r.width);
    this.H = Math.max(1, r.height);
    this.cv.width = Math.max(1, Math.round(this.W * dpr));
    this.cv.height = Math.max(1, Math.round(this.H * dpr));
    this.ctx.setTransform(dpr, 0, 0, dpr, 0, 0);

    if (this.bounds) {
      if (!this.hasCustomView || prevW <= 1 || prevH <= 1) this.fit();
      else {
        this.tx += (this.W - prevW) / 2;
        this.ty += (this.H - prevH) / 2;
      }
    }
    this.draw();
  }

  setContext(bounds, settings, resetView) {
    this.bounds = bounds;
    this.settings = settings;
    if (resetView || !this.hasCustomView) this.fit();
  }

  setLayer(layerData) {
    this.layer = layerData;
    this.draw();
  }

  clear() {
    this.layer = null;
    this.bounds = null;
    this.hasCustomView = false;
    this.draw();
  }

  fit() {
    if (!this.bounds) return;
    const pad = 26;
    const lwPad = (this.settings.LineW || 0.6) / 2;
    const minX = this.bounds.bMinX - lwPad;
    const maxX = this.bounds.bMaxX + lwPad;
    const minY = this.bounds.bMinY - lwPad;
    const maxY = this.bounds.bMaxY + lwPad;
    const w = Math.max(1e-3, maxX - minX);
    const h = Math.max(1e-3, maxY - minY);
    this.sc = Math.min((this.W - 2 * pad) / w, (this.H - 2 * pad) / h);
    this.sc0 = this.sc;
    const cx = (minX + maxX) / 2;
    const cy = (minY + maxY) / 2;
    this.tx = this.W / 2 - cx * this.sc;
    this.ty = this.H / 2 + cy * this.sc;
    this.hasCustomView = false;
  }

  _zoomAt(mx, my, factor) {
    const next = Math.max(this.sc0 * 0.15, Math.min(this.sc0 * 60, this.sc * factor));
    const k = next / this.sc;
    this.tx = mx - (mx - this.tx) * k;
    this.ty = my - (my - this.ty) * k;
    this.sc = next;
    this.hasCustomView = true;
  }

  _tx(x) { return this.tx + x * this.sc; }
  _ty(y) { return this.ty - y * this.sc; }

  draw() {
    const ctx = this.ctx;
    const th = this.getTheme();
    const W = this.W;
    const H = this.H;

    ctx.fillStyle = th.view;
    ctx.fillRect(0, 0, W, H);

    if (!this.layer || !this.bounds) {
      ctx.fillStyle = th.viewText;
      ctx.font = '13px system-ui, "Segoe UI", sans-serif';
      ctx.textAlign = 'center';
      ctx.textBaseline = 'middle';
      ctx.fillText(this.t('STL- oder STEP-Datei hierher ziehen'), W / 2, H / 2);
      ctx.textAlign = 'left';
      ctx.textBaseline = 'alphabetic';
      return;
    }

    this._drawPlate(ctx, th);

    const L = this.layer;

    // Outline, holes, islands
    ctx.strokeStyle = th.outline;
    ctx.lineWidth = 1;
    this._drawPolygon(ctx, L.outline);
    if (L.holes) {
      for (const h of L.holes) this._drawPolygon(ctx, h);
    }

    // Strokes
    const lw = Math.max(1, (this.settings.LineW || 0.6) * this.sc);
    const rw = Math.max(1, (this.settings.RibW || 0.4) * this.sc);
    ctx.lineCap = 'round';
    ctx.lineJoin = 'round';
    if (L.strokes) {
      for (const st of L.strokes) this._drawStroke(ctx, st, lw, rw);
    }

    // Shell guide centerline (dashed purple)
    if (L.guide && L.guide.length >= 4) {
      ctx.save();
      ctx.strokeStyle = 'rgba(200, 0, 200, 0.45)';
      ctx.lineWidth = Math.max(1.5, rw * 0.6);
      ctx.setLineDash([6, 5]);
      ctx.beginPath();
      let open = false;
      for (let i = 0; i < L.guide.length; i += 2) {
        const gx = L.guide[i];
        const gy = L.guide[i + 1];
        if (gx === null || gy === null) { open = false; continue; }
        const px = this._tx(gx), py = this._ty(gy);
        if (!open) { ctx.moveTo(px, py); open = true; }
        else ctx.lineTo(px, py);
      }
      ctx.stroke();
      ctx.restore();
    }

    // Spiral start dot
    if (L.strokes && L.strokes.length > 0) {
      const last = L.strokes[L.strokes.length - 1];
      if (last.xy && last.xy.length >= 2) {
        const sx = this._tx(last.xy[0]);
        const sy = this._ty(last.xy[1]);
        ctx.fillStyle = th.dot;
        ctx.beginPath();
        ctx.arc(sx, sy, 4, 0, Math.PI * 2);
        ctx.fill();
      }
    }

    // Corner label
    ctx.fillStyle = th.viewText;
    ctx.font = '12px system-ui, "Segoe UI", sans-serif';
    ctx.textBaseline = 'top';
    ctx.fillText(this.t('Schichtansicht (Draufsicht)'), 10, 8);
    ctx.textBaseline = 'alphabetic';
  }

  _drawPlate(ctx, th) {
    const bx = this.settings.BedX || 300;
    const by = this.settings.BedY || 300;
    const x0 = this._tx(0), x1 = this._tx(bx);
    const y0 = this._ty(by), y1 = this._ty(0);

    ctx.fillStyle = th.plate;
    ctx.fillRect(x0, y0, x1 - x0, y1 - y0);

    const nmax = Math.ceil(Math.max(bx, by));
    ctx.lineWidth = 1;

    if (this.sc >= 4) {
      ctx.strokeStyle = th.gridFine;
      ctx.beginPath();
      for (let i = 1; i < nmax; i++) {
        if (i % 10 === 0) continue;
        if (i < bx) { const px = this._tx(i); ctx.moveTo(px, y0); ctx.lineTo(px, y1); }
        if (i < by) { const py = this._ty(i); ctx.moveTo(x0, py); ctx.lineTo(x1, py); }
      }
      ctx.stroke();
    }

    ctx.strokeStyle = th.gridCoarse;
    ctx.beginPath();
    for (let i = 10; i < nmax; i += 10) {
      if (i < bx) { const px = this._tx(i); ctx.moveTo(px, y0); ctx.lineTo(px, y1); }
      if (i < by) { const py = this._ty(i); ctx.moveTo(x0, py); ctx.lineTo(x1, py); }
    }
    ctx.stroke();

    ctx.strokeStyle = th.gridBorder;
    ctx.lineWidth = 1.5;
    ctx.strokeRect(x0, y0, x1 - x0, y1 - y0);
  }

  _drawPolygon(ctx, pts) {
    if (!pts || pts.length < 6) return;
    ctx.beginPath();
    ctx.moveTo(this._tx(pts[0]), this._ty(pts[1]));
    for (let i = 2; i < pts.length; i += 2) {
      ctx.lineTo(this._tx(pts[i]), this._ty(pts[i + 1]));
    }
    ctx.closePath();
    ctx.stroke();
  }

  _drawStroke(ctx, st, lw, rw) {
    const xy = st.xy, k = st.k, t = st.t, fd = st.fd;
    const n = k.length;
    if (n < 2) return;

    const segWidth = (idx) => {
      const kind = k[idx];
      if (kind === 1 || kind === 4) return rw;
      if (kind === 2 && !fd[idx] && (t[idx - 1] > 0 || t[idx] > 0)) {
        return Math.max(1, lw * Math.max(0.25, 1 - 0.5 * (t[idx - 1] + t[idx])));
      }
      return lw;
    };

    let curKind = k[1];
    let curW = segWidth(1);
    ctx.beginPath();
    ctx.moveTo(this._tx(xy[0]), this._ty(xy[1]));
    let hasSeg = false;

    const flush = () => {
      if (!hasSeg) return;
      ctx.strokeStyle = KIND_COLOR[curKind] || KIND_COLOR[0];
      ctx.lineWidth = curW;
      ctx.stroke();
      hasSeg = false;
    };

    for (let i = 1; i < n; i++) {
      const px = this._tx(xy[2 * i]);
      const py = this._ty(xy[2 * i + 1]);
      if (t[i] >= 1 && t[i - 1] >= 1) {
        flush();
        ctx.beginPath();
        ctx.moveTo(px, py);
        if (i + 1 < n) { curKind = k[i + 1]; curW = segWidth(i + 1); }
        continue;
      }
      const sw = segWidth(i);
      if (k[i] !== curKind || Math.abs(sw - curW) > 0.25) {
        flush();
        curKind = k[i];
        curW = sw;
        ctx.beginPath();
        ctx.moveTo(this._tx(xy[2 * (i - 1)]), this._ty(xy[2 * (i - 1) + 1]));
      }
      ctx.lineTo(px, py);
      hasSeg = true;
    }
    flush();
  }
}
