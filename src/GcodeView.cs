// 3D-Vorschau des Druckpfads mit OpenGL – nach dem Vorbild von Cura und Orca/PrusaSlicer:
//  - jede Raupe als Strang in echter Linienbreite × Schichthöhe; Querschnitt als Raute (oben, rechts, unten,
//    links) mit weichen Normalen -> wirkt rund, zwischen den Schichten entstehen die typischen Rillen
//  - Licht fest zur Kamera (oben links + vorne rechts, Werte wie in PrusaSlicer/Orca), Tiefenpuffer statt
//    Durchsichtigkeit, Kantenglättung (Multisampling)
//  - alle Schichten einmal in den Grafikspeicher; die Schichtwahl zeichnet nur einen Ausschnitt davon
//  - Parallelprojektion (isometrisch), Druckplatte mit 1/10-mm-Raster wie bisher
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SeamlessSlicer
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    struct GVert { public float X, Y, Z; public sbyte NX, NY, NZ, NW; public byte R, G, B, A; }   // 20 Byte

    class GeoData
    {
        public GVert[] V; public int VCount;
        public uint[] I; public int ICount;
        public int[] LayerEnd;          // Anzahl Indizes bis einschließlich Schicht i
        public long Segments;
    }

    /// <summary>Baut aus den Schichten die Dreiecks-Streifen der Raupen (läuft im Hintergrund).</summary>
    static class PathMesh
    {
        const int Stride = 20;

        sealed class Buf
        {
            public GVert[] V = new GVert[1 << 16]; public int NV;
            public uint[] I = new uint[1 << 17]; public int NI;
            public void EnsureV(int add) { if (NV + add > V.Length) { int n = V.Length; while (NV + add > n) n *= 2; Array.Resize(ref V, n); } }
            public void EnsureI(int add) { if (NI + add > I.Length) { int n = I.Length; while (NI + add > n) n *= 2; Array.Resize(ref I, n); } }
            public uint Add(double x, double y, double z, double nx, double ny, double nz, Color c)
            {
                var v = new GVert
                {
                    X = (float)x, Y = (float)y, Z = (float)z,
                    NX = (sbyte)Math.Round(nx * 127), NY = (sbyte)Math.Round(ny * 127), NZ = (sbyte)Math.Round(nz * 127),
                    R = c.R, G = c.G, B = c.B, A = 255
                };
                V[NV] = v; return (uint)NV++;
            }
            /// <summary>Neuen Streifen an den bisherigen anhängen (zwei entartete Dreiecke dazwischen)</summary>
            public void StripStart(uint first) { if (NI > 0) { I[NI] = I[NI - 1]; NI++; I[NI++] = first; } }
        }

        public static GeoData Build(SliceResult r, Settings s, Func<byte, Color> color)
        {
            var b = new Buf();
            var layerEnd = new int[r.Layers.Count];
            long segs = 0;
            var xs = new List<double>(); var ys = new List<double>(); var zs = new List<double>(); var ks = new List<byte>(); var hs = new List<double>();
            for (int li = 0; li < r.Layers.Count; li++)
            {
                var L = r.Layers[li];
                double h = li == 0 ? s.FirstH : s.LayerH;
                foreach (var st in L.Strokes)
                {
                    var p = st.Pts; int n = p.Count;
                    if (n < 2) continue;
                    // Höhe je Punkt: Spirale steigt entlang des Pfads (F = Anteil der Schichthöhe)
                    double total = 0;
                    if (L.Spiral) for (int i = 1; i < n; i++) total += Math.Sqrt(Sq(p[i].X - p[i - 1].X) + Sq(p[i].Y - p[i - 1].Y));
                    xs.Clear(); ys.Clear(); zs.Clear(); ks.Clear(); hs.Clear();
                    double acc = 0;
                    for (int i = 0; i < n; i++)
                    {
                        if (i > 0) acc += Math.Sqrt(Sq(p[i].X - p[i - 1].X) + Sq(p[i].Y - p[i - 1].Y));
                        double z = L.Z1;
                        if (L.Spiral)
                        {
                            double f = p[i].F >= 0 ? p[i].F : (total > 0 ? acc / total : 1);
                            z = L.Z0 + f * (L.Z1 - L.Z0);
                        }
                        bool gapThin = p[i].Kind == 2 && !p[i].Fade && p[i].Thin > 0;
                        double hp = gapThin ? h : h * Math.Max(0, 1 - p[i].Thin);   // Auslaufrunde: dünner in Z; Gap-Fill: volle Schichthöhe
                        // Fahrt ohne Material (Auslaufrunde: hoch auf die Endhöhe, zurück zum Anfang): Strang hier beenden
                        if (i > 0 && p[i].Thin >= 1 && p[i - 1].Thin >= 1) Flush(b, xs, ys, zs, hs, ks, s, color, ref segs);
                        if (xs.Count > 0 && Math.Abs(p[i].X - xs[xs.Count - 1]) < 1e-4 && Math.Abs(p[i].Y - ys[ys.Count - 1]) < 1e-4)
                        {
                            // doppelter Punkt (Abschnitt ohne Länge) überspringen ...
                            if (Math.Abs(hp - hs[hs.Count - 1]) < 1e-9) { zs[zs.Count - 1] = Math.Max(zs[zs.Count - 1], z); continue; }
                            // ... außer die Dicke ändert sich dort (Beginn/Ende der Auslaufrunde): neuer Strang
                            Flush(b, xs, ys, zs, hs, ks, s, color, ref segs);
                        }
                        xs.Add(p[i].X); ys.Add(p[i].Y); zs.Add(z); ks.Add(p[i].Kind); hs.Add(hp);
                    }
                    Flush(b, xs, ys, zs, hs, ks, s, color, ref segs);
                }
                layerEnd[li] = b.NI;
            }
            return new GeoData { V = b.V, VCount = b.NV, I = b.I, ICount = b.NI, LayerEnd = layerEnd, Segments = segs };
        }

        /// <summary>Gesammelte Punkte als Stränge ausgeben (je Linienart, an scharfen Knicken getrennt) und leeren</summary>
        static void Flush(Buf b, List<double> xs, List<double> ys, List<double> zs, List<double> hs, List<byte> ks, Settings s, Func<byte, Color> color, ref long segs)
        {
            int m = xs.Count;
            // Läufe gleicher Art ohne scharfen Knick (> 100°) – dort neuer Strang mit Stirnflächen
            int a = 0;
            while (a < m - 1)
            {
                byte kind = ks[a + 1];
                int e = a + 1;
                while (e + 1 < m && ks[e + 1] == kind && !Sharp(xs, ys, e)) e++;
                bool rib = kind == 1 || kind == 4;
                double hw = (rib ? s.RibW : s.LineW) / 2;
                // Wand-, Füll- und Brim-Enden um eine halbe Breite verlängern (die gedruckte Raupe endet rund über
                // ihren Endpunkt hinaus; sonst sähe man an jedem Rippenansatz eine Kerbe in der Wand). Rippen
                // beginnen und enden in der Wandmitte – dort nicht, sonst ragten sie in die Rillen der Wand.
                Run(b, xs, ys, zs, hs, a, e, hw, color(kind), !rib);
                segs += e - a;
                a = e;
            }
            xs.Clear(); ys.Clear(); zs.Clear(); hs.Clear(); ks.Clear();
        }

        static double Sq(double v) { return v * v; }

        static bool Sharp(List<double> xs, List<double> ys, int j)
        {
            double ax = xs[j] - xs[j - 1], ay = ys[j] - ys[j - 1], bx = xs[j + 1] - xs[j], by = ys[j + 1] - ys[j];
            double la = Math.Sqrt(ax * ax + ay * ay), lb = Math.Sqrt(bx * bx + by * by);
            if (la < 1e-9 || lb < 1e-9) return false;
            return (ax * bx + ay * by) / (la * lb) < -0.17;   // Knick > 100°
        }

        /// <summary>Ein Strang über die Punkte a..e: je Punkt ein Querschnitt (oben, rechts, unten, links),
        /// an Knicken auf Gehrung (Seiten auf der Winkelhalbierenden), vier Seitenflächen als Streifen und
        /// Stirnflächen an Anfang und Ende.</summary>
        static void Run(Buf b, List<double> xs, List<double> ys, List<double> zs, List<double> hs, int a, int e, double hw, Color c, bool extend)
        {
            int cnt = e - a + 1;
            b.EnsureV(4 * cnt + 8); b.EnsureI(8 * cnt + 32);
            uint b0 = (uint)b.NV;
            double fdx = 0, fdy = 0, ldx = 0, ldy = 0;
            for (int j = a; j <= e; j++)
            {
                double rx, ry, sc = 1;
                double d0x = 0, d0y = 0, d1x = 0, d1y = 0;
                if (j > a) { d0x = xs[j] - xs[j - 1]; d0y = ys[j] - ys[j - 1]; double l = Math.Sqrt(d0x * d0x + d0y * d0y); d0x /= l; d0y /= l; }
                if (j < e) { d1x = xs[j + 1] - xs[j]; d1y = ys[j + 1] - ys[j]; double l = Math.Sqrt(d1x * d1x + d1y * d1y); d1x /= l; d1y /= l; }
                if (j == a) { rx = d1y; ry = -d1x; fdx = d1x; fdy = d1y; }
                else if (j == e) { rx = d0y; ry = -d0x; ldx = d0x; ldy = d0y; }
                else
                {
                    double sx = d0y + d1y, sy = -d0x - d1x, sl = Math.Sqrt(sx * sx + sy * sy);
                    if (sl < 1e-6) { rx = d0y; ry = -d0x; }
                    else
                    {
                        rx = sx / sl; ry = sy / sl;
                        sc = 1 / Math.Max(0.5, rx * d0y - ry * d0x);   // Gehrung, höchstens doppelte Breite
                    }
                }
                double x = xs[j], y = ys[j], zt = zs[j], zc = zt - hs[j] / 2, zb = zt - hs[j], w = hw * sc;
                if (extend && j == a) { x -= fdx * hw; y -= fdy * hw; }
                else if (extend && j == e) { x += ldx * hw; y += ldy * hw; }
                b.Add(x, y, zt, 0, 0, 1, c);                          // oben
                b.Add(x + rx * w, y + ry * w, zc, rx, ry, 0, c);      // rechts
                b.Add(x, y, zb, 0, 0, -1, c);                         // unten
                b.Add(x - rx * w, y - ry * w, zc, -rx, -ry, 0, c);    // links
            }
            for (uint f = 0; f < 4; f++)
            {
                uint u = f, v = (f + 1) & 3;
                b.StripStart(b0 + u);
                for (int j = 0; j < cnt; j++) { b.I[b.NI++] = b0 + 4 * (uint)j + u; b.I[b.NI++] = b0 + 4 * (uint)j + v; }
            }
            Cap(b, b0, -fdx, -fdy, c);
            Cap(b, b0 + 4 * (uint)(cnt - 1), ldx, ldy, c);
        }

        static void Cap(Buf b, uint ring, double nx, double ny, Color c)
        {
            uint s = (uint)b.NV;
            for (uint k = 0; k < 4; k++)
            {
                var q = b.V[ring + k];
                b.Add(q.X, q.Y, q.Z, nx, ny, 0, c);
            }
            b.StripStart(s);
            b.I[b.NI++] = s; b.I[b.NI++] = s + 1; b.I[b.NI++] = s + 3; b.I[b.NI++] = s + 2;   // oben, rechts, links, unten
        }
    }

    public class GcodeView : Control
    {
        IntPtr hdc, hrc; bool glOk; string glInfo = "";
        bool vboOk; readonly uint[] bufs = new uint[2];
        GeoData geo; bool uploaded, onGpu;
        GCHandle pinV, pinI; bool pinned;
        SliceResult lastResult; Settings lastSettings;
        int showLayer = int.MaxValue, version;
        double bedX = 300, bedY = 300;
        double tcx = 150, tcy = 150, tcz = 0, rad = 180;        // Blickpunkt und Größe des Teils
        const float IsoPitch = 0.61548f;                        // isometrisch: 35,264° von oben
        float yaw = (float)(Math.PI / 4), pitch = IsoPitch; double zoom = 1; float panX, panY;
        Point dragStart; bool rotating, panning; float dragYaw, dragPitch, dragPanX, dragPanY;
        uint hintTex; int hintW, hintH, hintTW, hintTH;

        public Func<byte, Color> KindColor = k => Color.Gray;
        public Color Background = Color.White;
        // Druckplatte und Hinweistext (hell wie bisher; im Dunkelmodus über SetTheme)
        Color plateC = Color.FromArgb(250, 250, 251), fineC = Color.FromArgb(232, 232, 236), coarseC = Color.FromArgb(200, 200, 208),
              borderC = Color.FromArgb(160, 160, 170), textC = Color.FromArgb(110, 110, 120);
        bool hintDirty;

        /// <summary>Farben für Hintergrund, Platte, Raster und Hinweistext setzen (hell/dunkel)</summary>
        public void SetTheme(Color bg, Color plate, Color fine, Color coarse, Color border, Color text)
        {
            Background = bg; plateC = plate; fineC = fine; coarseC = coarse; borderC = border; textC = text;
            hintDirty = true; Invalidate();
        }

        /// <summary>Texte neu erzeugen (nach Sprachwechsel)</summary>
        public void UpdateTexts() { hintDirty = true; hintLongW = -1; Invalidate(); }
        public int Samples { get; private set; }
        public string RendererInfo { get { return glInfo; } }
        public double LastFrameMs { get; private set; }
        public long Segments { get { return geo != null ? geo.Segments : 0; } }
        public bool GeometryReady { get { return uploaded; } }
        public string LastError { get; private set; }

        public GcodeView()
        {
            SetStyle(ControlStyles.Opaque | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            SetStyle(ControlStyles.OptimizedDoubleBuffer, false);
            DoubleBuffered = false;
        }

        protected override CreateParams CreateParams
        {
            get { var cp = base.CreateParams; cp.ClassStyle |= 0x20 | 0x1 | 0x2; return cp; }   // CS_OWNDC | CS_VREDRAW | CS_HREDRAW
        }

        // ------------------------------------------------------------ Daten
        /// <summary>Neues Ergebnis anzeigen. Die Stränge werden im Hintergrund gebaut; bis dahin bleibt das alte Bild
        /// (bei einem neuen Modell nur die Druckplatte).</summary>
        public void SetResult(SliceResult r, Settings s, bool newModel)
        {
            bedX = s.BedX; bedY = s.BedY;
            lastResult = r; lastSettings = s;
            int ver = ++version;
            if (r == null || r.Layers.Count == 0)
            {
                DropGeometry();
                tcx = bedX / 2; tcy = bedY / 2; tcz = 0; rad = Math.Max(bedX, bedY) * 0.6;
                Invalidate(); return;
            }
            tcx = (r.MinX + r.MaxX) / 2; tcy = (r.MinY + r.MaxY) / 2; tcz = r.Height / 2;
            rad = Math.Max(1, Math.Max(Math.Max(r.MaxX - r.MinX, r.MaxY - r.MinY), r.Height) * 0.75);
            if (newModel) { DropGeometry(); ResetView(); }
            var colorOf = KindColor;
            Task.Run(() =>
            {
                GeoData g = null; string err = null;
                try { g = PathMesh.Build(r, s, colorOf); } catch (Exception ex) { err = ex.ToString(); }
                try { BeginInvoke(new Action(() => Adopt(ver, g, err))); } catch (InvalidOperationException) { }   // Fenster schon zu
            });
        }

        /// <summary>Fertig gebaute Stränge übernehmen (im Fenster-Thread, dort ist der OpenGL-Kontext aktiv)</summary>
        void Adopt(int ver, GeoData g, string err)
        {
            if (ver != version || IsDisposed) return;
            if (err != null) { LastError = err; return; }
            try
            {
                DropGeometry();
                geo = g;
                if (IsHandleCreated && glOk) Upload();
            }
            catch (Exception ex) { LastError = ex.ToString(); }
            Invalidate();
        }

        /// <summary>Nur bis zu dieser Schicht zeichnen (wie Cura/Orca: darüber ausgeblendet)</summary>
        public int ShowLayer
        {
            get { return showLayer; }
            set { if (showLayer != value) { showLayer = value; Invalidate(); } }
        }

        public void SetBed(double bx, double by)
        {
            bedX = bx; bedY = by;
            if (lastResult == null) { tcx = bedX / 2; tcy = bedY / 2; tcz = 0; rad = Math.Max(bedX, bedY) * 0.6; }
            Invalidate();
        }

        public void ResetView()
        {
            yaw = (float)(Math.PI / 4); pitch = IsoPitch; zoom = 1; panX = panY = 0;
            Invalidate();
        }

        void DropGeometry()
        {
            if (glOk && onGpu)
            {
                GL.wglMakeCurrent(hdc, hrc);
                GL.DeleteBuffers(2, bufs); bufs[0] = bufs[1] = 0;
            }
            onGpu = false;
            if (pinned) { pinV.Free(); pinI.Free(); pinned = false; }
            geo = null; uploaded = false;
        }

        void Upload()
        {
            if (geo == null || !glOk) return;
            GL.wglMakeCurrent(hdc, hrc);
            bool done = false;
            if (vboOk)
            {
                while (GL.GetError() != 0) { }
                GL.GenBuffers(2, bufs);
                var hv = GCHandle.Alloc(geo.V, GCHandleType.Pinned);
                var hi = GCHandle.Alloc(geo.I, GCHandleType.Pinned);
                try
                {
                    GL.BindBuffer(GL.ARRAY_BUFFER, bufs[0]);
                    GL.BufferData(GL.ARRAY_BUFFER, new IntPtr((long)geo.VCount * 20), hv.AddrOfPinnedObject(), GL.STATIC_DRAW);
                    GL.BindBuffer(GL.ELEMENT_ARRAY_BUFFER, bufs[1]);
                    GL.BufferData(GL.ELEMENT_ARRAY_BUFFER, new IntPtr((long)geo.ICount * 4), hi.AddrOfPinnedObject(), GL.STATIC_DRAW);
                    GL.BindBuffer(GL.ARRAY_BUFFER, 0); GL.BindBuffer(GL.ELEMENT_ARRAY_BUFFER, 0);
                }
                finally { hv.Free(); hi.Free(); }
                done = GL.GetError() == 0;
                onGpu = true;
                if (done) { geo.V = null; geo.I = null; }      // liegt jetzt im Grafikspeicher
                else { GL.DeleteBuffers(2, bufs); bufs[0] = bufs[1] = 0; onGpu = false; }
            }
            if (!done)
            {
                // ohne Puffer-Erweiterung (oder zu wenig Grafikspeicher): direkt aus dem Arbeitsspeicher zeichnen
                pinV = GCHandle.Alloc(geo.V, GCHandleType.Pinned);
                pinI = GCHandle.Alloc(geo.I, GCHandleType.Pinned);
                pinned = true;
            }
            uploaded = true;
        }

        // ------------------------------------------------------------ OpenGL einrichten
        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            InitGL();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            if (glOk)
            {
                DropGeometry();
                if (hintTex != 0) { GL.wglMakeCurrent(hdc, hrc); GL.DeleteTextures(1, new[] { hintTex }); hintTex = 0; }
                GL.wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
                GL.wglDeleteContext(hrc); hrc = IntPtr.Zero;
            }
            if (hdc != IntPtr.Zero) { GL.ReleaseDC(Handle, hdc); hdc = IntPtr.Zero; }
            glOk = false;
            base.OnHandleDestroyed(e);
        }

        void InitGL()
        {
            glOk = false;
            try
            {
                GL.LoadLibrary("opengl32.dll");
                hdc = GL.GetDC(Handle);
                int samples;
                int fmt = GL.ChooseMultisampleFormat(hdc, out samples);
                var pfd = GL.BasicPfd();
                if (fmt > 0) GL.DescribePixelFormat(hdc, fmt, (uint)Marshal.SizeOf(typeof(GL.PIXELFORMATDESCRIPTOR)), ref pfd);
                else { fmt = GL.ChoosePixelFormat(hdc, ref pfd); samples = 0; }
                if (fmt == 0 || !GL.SetPixelFormat(hdc, fmt, ref pfd)) { glInfo = "kein passendes Pixelformat"; return; }
                hrc = GL.wglCreateContext(hdc);
                if (hrc == IntPtr.Zero || !GL.wglMakeCurrent(hdc, hrc)) { glInfo = "kein OpenGL-Kontext"; return; }
                Samples = samples;
                vboOk = GL.LoadBufferFunctions();
                glInfo = GL.GetString(GL.RENDERER) + " · OpenGL " + GL.GetString(GL.VERSION) + " · " + samples + "× Kantenglättung" + (vboOk ? "" : " · ohne Grafikpuffer");
                SetupState();
                glOk = true;
                if (geo == null && lastResult != null) SetResult(lastResult, lastSettings, false);   // nach neu erzeugtem Fenster
            }
            catch (Exception ex) { glInfo = ex.Message; glOk = false; }
        }

        void SetupState()
        {
            GL.Enable(GL.DEPTH_TEST); GL.DepthFunc(GL.LEQUAL);
            GL.ShadeModel(GL.SMOOTH);
            GL.Disable(GL.DITHER);
            GL.Enable(GL.COLOR_MATERIAL); GL.ColorMaterial(GL.FRONT_AND_BACK, GL.AMBIENT_AND_DIFFUSE);
            GL.Materialfv(GL.FRONT_AND_BACK, GL.SPECULAR, new[] { 1f, 1f, 1f, 1f });
            GL.Materialf(GL.FRONT_AND_BACK, GL.SHININESS, 20f);
            GL.LightModelfv(GL.LIGHT_MODEL_AMBIENT, new[] { 0.42f, 0.42f, 0.42f, 1f });
            GL.LightModeli(GL.LIGHT_MODEL_TWO_SIDE, 0);
            // Licht im Kamera-System (bei Einheitsmatrix gesetzt): oben links und vorne rechts wie PrusaSlicer/Orca
            GL.MatrixMode(GL.MODELVIEW); GL.LoadIdentity();
            GL.Lightfv(GL.LIGHT0, GL.POSITION, new[] { -0.4575f, 0.4575f, 0.7625f, 0f });
            GL.Lightfv(GL.LIGHT0, GL.AMBIENT, new[] { 0f, 0f, 0f, 1f });
            GL.Lightfv(GL.LIGHT0, GL.DIFFUSE, new[] { 0.6f, 0.6f, 0.6f, 1f });
            GL.Lightfv(GL.LIGHT0, GL.SPECULAR, new[] { 0.12f, 0.12f, 0.12f, 1f });
            GL.Lightfv(GL.LIGHT1, GL.POSITION, new[] { 0.6985f, 0.1397f, 0.6985f, 0f });
            GL.Lightfv(GL.LIGHT1, GL.AMBIENT, new[] { 0f, 0f, 0f, 1f });
            GL.Lightfv(GL.LIGHT1, GL.DIFFUSE, new[] { 0.3f, 0.3f, 0.3f, 1f });
            GL.Lightfv(GL.LIGHT1, GL.SPECULAR, new[] { 0f, 0f, 0f, 1f });
            GL.Enable(GL.LIGHT0); GL.Enable(GL.LIGHT1);
        }

        // ------------------------------------------------------------ Zeichnen
        protected override void OnPaint(PaintEventArgs e)
        {
            if (!glOk)
            {
                e.Graphics.Clear(Background);
                using (var br = new SolidBrush(textC))
                using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    e.Graphics.DrawString(L10n.F("3D-Ansicht nicht verfügbar (OpenGL: {0})", glInfo), Font, br, ClientRectangle, sf);
                return;
            }
            GL.wglMakeCurrent(hdc, hrc);
            var sw = Stopwatch.StartNew();
            Render();
            GL.SwapBuffers(hdc);
            LastFrameMs = sw.Elapsed.TotalMilliseconds;
        }

        double PxPerMm(int W, int H) { return Math.Min(W, H) / (2 * rad) * zoom; }

        void Render()
        {
            int W = Math.Max(1, ClientSize.Width), H = Math.Max(1, ClientSize.Height);
            GL.Viewport(0, 0, W, H);
            GL.ClearColor(Background.R / 255f, Background.G / 255f, Background.B / 255f, 1f);
            GL.Clear(GL.COLOR_BUFFER_BIT | GL.DEPTH_BUFFER_BIT);
            double sc = PxPerMm(W, H);
            double D = 4 * (Math.Max(bedX, bedY) + rad) + 100;
            GL.MatrixMode(GL.PROJECTION); GL.LoadIdentity();
            GL.Ortho(-W / (2 * sc), W / (2 * sc), -H / (2 * sc), H / (2 * sc), -D, D);
            GL.MatrixMode(GL.MODELVIEW); GL.LoadMatrixf(ViewMatrix(sc));
            bool below = pitch < -0.01f;            // von unten: Platte zuletzt und durchscheinend
            if (!below) DrawBed(sc, false);
            DrawModel();
            if (below) DrawBed(sc, true);
            DrawHint(W, H);
        }

        /// <summary>Welt -> Kamera, Drehung wie bisher (Gieren um Z, dann Neigen), Verschieben in Pixeln</summary>
        float[] ViewMatrix(double sc)
        {
            double ca = Math.Cos(yaw), sa = Math.Sin(yaw), cb = Math.Cos(pitch), sb = Math.Sin(pitch);
            double r00 = ca, r01 = -sa, r02 = 0;
            double r10 = sa * sb, r11 = ca * sb, r12 = cb;
            double r20 = -sa * cb, r21 = -ca * cb, r22 = sb;
            double tx = -(r00 * tcx + r01 * tcy + r02 * tcz) + panX / sc;
            double ty = -(r10 * tcx + r11 * tcy + r12 * tcz) - panY / sc;
            double tz = -(r20 * tcx + r21 * tcy + r22 * tcz);
            return new[] { (float)r00, (float)r10, (float)r20, 0f, (float)r01, (float)r11, (float)r21, 0f,
                           (float)r02, (float)r12, (float)r22, 0f, (float)tx, (float)ty, (float)tz, 1f };
        }

        void DrawBed(double sc, bool translucent)
        {
            GL.Disable(GL.LIGHTING);
            float bx = (float)bedX, by = (float)bedY;
            byte al = translucent ? (byte)90 : (byte)255;
            if (translucent) { GL.Enable(GL.BLEND); GL.BlendFunc(GL.SRC_ALPHA, GL.ONE_MINUS_SRC_ALPHA); GL.DepthMask(0); }
            // Platte etwas nach hinten versetzt, damit Raster und erste Schicht sauber davor liegen
            GL.Enable(GL.POLYGON_OFFSET_FILL); GL.PolygonOffset(1f, 4f);
            GL.Color4ub(plateC.R, plateC.G, plateC.B, al);
            GL.Begin(GL.QUADS); GL.Vertex3f(0, 0, 0); GL.Vertex3f(bx, 0, 0); GL.Vertex3f(bx, by, 0); GL.Vertex3f(0, by, 0); GL.End();
            GL.Disable(GL.POLYGON_OFFSET_FILL);
            // Raster wie bei Cura: 1 mm fein (nur wenn dicht genug), 10 mm grob, Rand
            double px = sc * Math.Max(0.2, Math.Abs(Math.Sin(pitch)));
            int nmax = (int)Math.Ceiling(Math.Max(bedX, bedY));
            GL.LineWidth(1f);
            if (px >= 4)
            {
                GL.Color4ub(fineC.R, fineC.G, fineC.B, al);
                GL.Begin(GL.LINES);
                for (int i = 1; i < nmax; i++)
                {
                    if (i % 10 == 0) continue;
                    if (i < bx) { GL.Vertex3f(i, 0, 0); GL.Vertex3f(i, by, 0); }
                    if (i < by) { GL.Vertex3f(0, i, 0); GL.Vertex3f(bx, i, 0); }
                }
                GL.End();
            }
            GL.Color4ub(coarseC.R, coarseC.G, coarseC.B, al);
            GL.Begin(GL.LINES);
            for (int i = 10; i < nmax; i += 10)
            {
                if (i < bx) { GL.Vertex3f(i, 0, 0); GL.Vertex3f(i, by, 0); }
                if (i < by) { GL.Vertex3f(0, i, 0); GL.Vertex3f(bx, i, 0); }
            }
            GL.End();
            GL.LineWidth(1.5f);
            GL.Color4ub(borderC.R, borderC.G, borderC.B, al);
            GL.Begin(GL.LINE_LOOP); GL.Vertex3f(0, 0, 0); GL.Vertex3f(bx, 0, 0); GL.Vertex3f(bx, by, 0); GL.Vertex3f(0, by, 0); GL.End();
            GL.LineWidth(1f);
            if (translucent) { GL.Disable(GL.BLEND); GL.DepthMask(1); }
        }

        void DrawModel()
        {
            if (!uploaded || geo == null || geo.LayerEnd.Length == 0) return;
            int li = Math.Max(0, Math.Min(showLayer, geo.LayerEnd.Length - 1));
            int count = geo.LayerEnd[li];
            if (count <= 0) return;
            GL.Enable(GL.LIGHTING);
            GL.EnableClientState(GL.VERTEX_ARRAY); GL.EnableClientState(GL.NORMAL_ARRAY); GL.EnableClientState(GL.COLOR_ARRAY);
            if (onGpu)
            {
                GL.BindBuffer(GL.ARRAY_BUFFER, bufs[0]);
                GL.VertexPointer(3, GL.FLOAT, 20, IntPtr.Zero);
                GL.NormalPointer(GL.BYTE, 20, new IntPtr(12));
                GL.ColorPointer(4, GL.UNSIGNED_BYTE, 20, new IntPtr(16));
                GL.BindBuffer(GL.ELEMENT_ARRAY_BUFFER, bufs[1]);
                GL.DrawElements(GL.TRIANGLE_STRIP, count, GL.UNSIGNED_INT, IntPtr.Zero);
                GL.BindBuffer(GL.ARRAY_BUFFER, 0); GL.BindBuffer(GL.ELEMENT_ARRAY_BUFFER, 0);
            }
            else if (pinned)
            {
                IntPtr pv = pinV.AddrOfPinnedObject();
                GL.VertexPointer(3, GL.FLOAT, 20, pv);
                GL.NormalPointer(GL.BYTE, 20, IntPtr.Add(pv, 12));
                GL.ColorPointer(4, GL.UNSIGNED_BYTE, 20, IntPtr.Add(pv, 16));
                GL.DrawElements(GL.TRIANGLE_STRIP, count, GL.UNSIGNED_INT, pinI.AddrOfPinnedObject());
            }
            GL.DisableClientState(GL.VERTEX_ARRAY); GL.DisableClientState(GL.NORMAL_ARRAY); GL.DisableClientState(GL.COLOR_ARRAY);
            GL.Disable(GL.LIGHTING);
        }

        const string HintLong = "Links ziehen: drehen · Mausrad: zoomen · Rechts ziehen: verschieben · Doppelklick: zurück · Tasten 0–6: Ansichten";
        const string HintShort = "Ziehen: drehen · Rad: zoomen · Rechts: verschieben · 0–6: Ansichten";
        string hintShown; int hintLongW = -1;

        void DrawHint(int W, int H)
        {
            // langer Hinweis, wenn er hineinpasst, sonst die kurze Fassung (in der eingestellten Sprache)
            string longT = L10n.T(HintLong), shortT = L10n.T(HintShort);
            if (hintLongW < 0) hintLongW = MeasureHint(longT);
            string want = hintLongW + 16 <= W ? longT : shortT;
            if (hintTex != 0 && (want != hintShown || hintDirty)) { GL.DeleteTextures(1, new[] { hintTex }); hintTex = 0; }
            hintDirty = false;
            if (hintTex == 0) MakeHintTexture(want);
            if (hintTex == 0) return;
            GL.MatrixMode(GL.PROJECTION); GL.LoadIdentity(); GL.Ortho(0, W, H, 0, -1, 1);
            GL.MatrixMode(GL.MODELVIEW); GL.LoadIdentity();
            GL.Disable(GL.DEPTH_TEST);
            GL.Enable(GL.BLEND); GL.BlendFunc(GL.SRC_ALPHA, GL.ONE_MINUS_SRC_ALPHA);
            GL.Enable(GL.TEXTURE_2D); GL.BindTexture(GL.TEXTURE_2D, hintTex);
            GL.Color4ub(255, 255, 255, 255);
            float u = hintW / (float)hintTW, v = hintH / (float)hintTH, x0 = 8, y0 = 8;
            GL.Begin(GL.QUADS);
            GL.TexCoord2f(0, 0); GL.Vertex2f(x0, y0);
            GL.TexCoord2f(u, 0); GL.Vertex2f(x0 + hintW, y0);
            GL.TexCoord2f(u, v); GL.Vertex2f(x0 + hintW, y0 + hintH);
            GL.TexCoord2f(0, v); GL.Vertex2f(x0, y0 + hintH);
            GL.End();
            GL.Disable(GL.TEXTURE_2D); GL.Disable(GL.BLEND);
            GL.Enable(GL.DEPTH_TEST);
        }

        int MeasureHint(string text)
        {
            using (var tmp = new Bitmap(1, 1)) using (var g = Graphics.FromImage(tmp)) return (int)Math.Ceiling(g.MeasureString(text, Font).Width) + 2;
        }

        void MakeHintTexture(string text)
        {
            SizeF sz;
            using (var tmp = new Bitmap(1, 1)) using (var g = Graphics.FromImage(tmp)) sz = g.MeasureString(text, Font);
            hintShown = text;
            hintW = (int)Math.Ceiling(sz.Width) + 2; hintH = (int)Math.Ceiling(sz.Height) + 2;
            hintTW = 1; while (hintTW < hintW) hintTW <<= 1;
            hintTH = 1; while (hintTH < hintH) hintTH <<= 1;
            using (var bmp = new Bitmap(hintTW, hintTH, PixelFormat.Format32bppArgb))
            {
                using (var g = Graphics.FromImage(bmp))
                using (var br = new SolidBrush(textC))
                {
                    g.Clear(Color.Transparent);
                    g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                    g.DrawString(text, Font, br, 1, 1);
                }
                var data = bmp.LockBits(new Rectangle(0, 0, hintTW, hintTH), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    var t = new uint[1]; GL.GenTextures(1, t); hintTex = t[0];
                    GL.BindTexture(GL.TEXTURE_2D, hintTex);
                    GL.TexParameteri(GL.TEXTURE_2D, GL.TEXTURE_MIN_FILTER, GL.NEAREST);
                    GL.TexParameteri(GL.TEXTURE_2D, GL.TEXTURE_MAG_FILTER, GL.NEAREST);
                    GL.TexParameteri(GL.TEXTURE_2D, GL.TEXTURE_WRAP_S, GL.CLAMP);
                    GL.TexParameteri(GL.TEXTURE_2D, GL.TEXTURE_WRAP_T, GL.CLAMP);
                    GL.PixelStorei(GL.UNPACK_ALIGNMENT, 4);
                    GL.TexImage2D(GL.TEXTURE_2D, 0, (int)GL.RGBA8, hintTW, hintTH, 0, GL.BGRA_EXT, GL.UNSIGNED_BYTE, data.Scan0);
                }
                finally { bmp.UnlockBits(data); }
            }
        }

        // ------------------------------------------------------------ Bedienung (wie bisher, dazu Ansichten wie in Orca)
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            dragStart = e.Location;
            if (e.Button == MouseButtons.Left) { rotating = true; dragYaw = yaw; dragPitch = pitch; }
            else if (e.Button == MouseButtons.Right || e.Button == MouseButtons.Middle) { panning = true; dragPanX = panX; dragPanY = panY; }
        }

        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); rotating = panning = false; }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (panning)
            {
                panX = dragPanX + (e.X - dragStart.X); panY = dragPanY + (e.Y - dragStart.Y);
                Invalidate(); return;
            }
            if (!rotating) return;
            yaw = dragYaw + (e.X - dragStart.X) * 0.01f;
            pitch = Math.Max(-1.55f, Math.Min(1.55f, dragPitch + (e.Y - dragStart.Y) * 0.01f));
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            // zur Mausposition hin zoomen: Punkt unter dem Mauszeiger bleibt stehen
            double f = Math.Pow(1.15, e.Delta / 120.0);
            double nz = Math.Max(0.2, Math.Min(80, zoom * f)); f = nz / zoom;
            double cxs = Width / 2.0 + panX, cys = Height / 2.0 + panY;
            panX = (float)(e.X - Width / 2.0 - (e.X - cxs) * f);
            panY = (float)(e.Y - Height / 2.0 - (e.Y - cys) * f);
            zoom = nz;
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            var f = FindForm();
            if (f != null && f.ContainsFocus) Focus();   // Mausrad wirkt sofort
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e) { base.OnMouseDoubleClick(e); ResetView(); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            // Ansichten wie in Orca: 0 isometrisch, 1 oben, 2 unten, 3 vorne, 4 hinten, 5 links, 6 rechts
            int k = -1;
            if (e.KeyCode >= Keys.D0 && e.KeyCode <= Keys.D6) k = e.KeyCode - Keys.D0;
            else if (e.KeyCode >= Keys.NumPad0 && e.KeyCode <= Keys.NumPad6) k = e.KeyCode - Keys.NumPad0;
            if (k < 0) return;
            float hp = (float)(Math.PI / 2);
            switch (k)
            {
                case 0: yaw = (float)(Math.PI / 4); pitch = IsoPitch; break;
                case 1: yaw = 0; pitch = hp; break;
                case 2: yaw = 0; pitch = -hp; break;
                case 3: yaw = 0; pitch = 0; break;
                case 4: yaw = (float)Math.PI; pitch = 0; break;
                case 5: yaw = hp; pitch = 0; break;
                case 6: yaw = -hp; pitch = 0; break;
            }
            zoom = 1; panX = panY = 0;
            e.Handled = true;
            Invalidate();
        }

        // ------------------------------------------------------------ für Tests
        /// <summary>Bild rendern und als Bitmap zurückgeben (liest den Bildpuffer)</summary>
        public Bitmap Snapshot()
        {
            if (!glOk) return null;
            GL.wglMakeCurrent(hdc, hrc);
            Render(); GL.Finish();
            int W = Math.Max(1, ClientSize.Width), H = Math.Max(1, ClientSize.Height);
            var bmp = new Bitmap(W, H, PixelFormat.Format32bppRgb);
            var data = bmp.LockBits(new Rectangle(0, 0, W, H), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            try
            {
                GL.PixelStorei(GL.PACK_ALIGNMENT, 4);
                GL.ReadBuffer(GL.BACK);
                GL.ReadPixels(0, 0, W, H, GL.BGRA_EXT, GL.UNSIGNED_BYTE, data.Scan0);
            }
            finally { bmp.UnlockBits(data); }
            GL.SwapBuffers(hdc);
            bmp.RotateFlip(RotateFlipType.RotateNoneFlipY);
            return bmp;
        }

        /// <summary>Ein Bild zeichnen und warten, bis die Grafikkarte fertig ist; Dauer in ms</summary>
        public double MeasureFrame(float yawStep)
        {
            if (!glOk) return -1;
            GL.wglMakeCurrent(hdc, hrc);
            yaw += yawStep;
            var sw = Stopwatch.StartNew();
            Render(); GL.Finish();
            double ms = sw.Elapsed.TotalMilliseconds;
            GL.SwapBuffers(hdc);
            return ms;
        }

        public void SetCamera(float yawRad, float pitchRad, double zoomF)
        {
            yaw = yawRad; pitch = pitchRad; zoom = zoomF; panX = panY = 0; Invalidate();
        }
    }
}
