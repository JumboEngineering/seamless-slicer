// 3D-Raupen-Geometrie für WebGL2 – 1:1 aus src/GcodeView.cs (PathMesh), ohne System.Drawing
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace SeamlessSlicer.Wasm
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    internal struct Rgb
    {
        public byte R, G, B;
        public Rgb(byte r, byte g, byte b) { R = r; G = g; B = b; }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    internal struct GVert
    {
        public float X, Y, Z;
        public sbyte NX, NY, NZ, NW;
        public byte R, G, B, A;
    }

    internal sealed class GeoBytes
    {
        public byte[] Vertices;
        public byte[] Indices;
        public int VCount;
        public int ICount;
        public int[] LayerEnd;
        public long Segments;
    }

    internal static class PathMeshWasm
    {
        static readonly Rgb CWall = new Rgb(215, 35, 35);
        static readonly Rgb CRib  = new Rgb(222, 168, 0);
        static readonly Rgb CFill = new Rgb(60, 160, 90);
        static readonly Rgb CBrim = new Rgb(60, 120, 215);
        static readonly Rgb CConn = new Rgb(255, 200, 90);

        static Rgb KindColor(byte k)
        {
            switch (k)
            {
                case 1: return CRib;
                case 4: return CConn;
                case 2: return CFill;
                case 3: return CBrim;
                default: return CWall;
            }
        }

        sealed class Buf
        {
            public GVert[] V = new GVert[1 << 16];
            public int NV;
            public uint[] I = new uint[1 << 17];
            public int NI;

            public void EnsureV(int add)
            {
                if (NV + add > V.Length)
                {
                    int n = V.Length;
                    while (NV + add > n) n *= 2;
                    Array.Resize(ref V, n);
                }
            }

            public void EnsureI(int add)
            {
                if (NI + add > I.Length)
                {
                    int n = I.Length;
                    while (NI + add > n) n *= 2;
                    Array.Resize(ref I, n);
                }
            }

            public uint Add(double x, double y, double z, double nx, double ny, double nz, Rgb c)
            {
                V[NV] = new GVert
                {
                    X = (float)x,
                    Y = (float)y,
                    Z = (float)z,
                    NX = (sbyte)Math.Round(nx * 127),
                    NY = (sbyte)Math.Round(ny * 127),
                    NZ = (sbyte)Math.Round(nz * 127),
                    NW = 0,
                    R = c.R,
                    G = c.G,
                    B = c.B,
                    A = 255
                };
                return (uint)NV++;
            }

            public void StripStart(uint first)
            {
                if (NI > 0)
                {
                    I[NI] = I[NI - 1];
                    NI++;
                    I[NI++] = first;
                }
            }
        }

        public static GeoBytes Build(SliceResult r, Settings s)
        {
            var b = new Buf();
            var layerEnd = new int[r.Layers.Count];
            long segs = 0;
            var xs = new List<double>();
            var ys = new List<double>();
            var zs = new List<double>();
            var ks = new List<byte>();
            var hs = new List<double>();

            for (int li = 0; li < r.Layers.Count; li++)
            {
                var L = r.Layers[li];
                double h = li == 0 ? s.FirstH : s.LayerH;
                foreach (var st in L.Strokes)
                {
                    var p = st.Pts;
                    int n = p.Count;
                    if (n < 2) continue;
                    double total = 0;
                    if (L.Spiral)
                        for (int i = 1; i < n; i++)
                            total += Math.Sqrt(Sq(p[i].X - p[i - 1].X) + Sq(p[i].Y - p[i - 1].Y));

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
                        double hp = gapThin ? h : h * Math.Max(0, 1 - p[i].Thin);

                        if (i > 0 && p[i].Thin >= 1 && p[i - 1].Thin >= 1)
                            Flush(b, xs, ys, zs, hs, ks, s, ref segs);

                        if (xs.Count > 0 && Math.Abs(p[i].X - xs[xs.Count - 1]) < 1e-4 && Math.Abs(p[i].Y - ys[ys.Count - 1]) < 1e-4)
                        {
                            if (Math.Abs(hp - hs[hs.Count - 1]) < 1e-9)
                            {
                                zs[zs.Count - 1] = Math.Max(zs[zs.Count - 1], z);
                                continue;
                            }
                            Flush(b, xs, ys, zs, hs, ks, s, ref segs);
                        }
                        xs.Add(p[i].X); ys.Add(p[i].Y); zs.Add(z); ks.Add(p[i].Kind); hs.Add(hp);
                    }
                    Flush(b, xs, ys, zs, hs, ks, s, ref segs);
                }
                layerEnd[li] = b.NI;
            }

            byte[] vBytes = MemoryMarshal.AsBytes(b.V.AsSpan(0, b.NV)).ToArray();
            byte[] iBytes = MemoryMarshal.AsBytes(b.I.AsSpan(0, b.NI)).ToArray();

            return new GeoBytes
            {
                Vertices = vBytes,
                Indices = iBytes,
                VCount = b.NV,
                ICount = b.NI,
                LayerEnd = layerEnd,
                Segments = segs
            };
        }

        static void Flush(Buf b, List<double> xs, List<double> ys, List<double> zs, List<double> hs, List<byte> ks, Settings s, ref long segs)
        {
            int m = xs.Count;
            int a = 0;
            while (a < m - 1)
            {
                byte kind = ks[a + 1];
                int e = a + 1;
                while (e + 1 < m && ks[e + 1] == kind && !Sharp(xs, ys, e)) e++;
                bool rib = kind == 1 || kind == 4;
                double hw = (rib ? s.RibW : s.LineW) / 2;
                Run(b, xs, ys, zs, hs, a, e, hw, KindColor(kind), !rib);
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
            return (ax * bx + ay * by) / (la * lb) < -0.17;
        }

        static void Run(Buf b, List<double> xs, List<double> ys, List<double> zs, List<double> hs, int a, int e, double hw, Rgb c, bool extend)
        {
            int cnt = e - a + 1;
            b.EnsureV(4 * cnt + 8);
            b.EnsureI(8 * cnt + 32);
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
                        sc = 1 / Math.Max(0.5, rx * d0y - ry * d0x);
                    }
                }
                double x = xs[j], y = ys[j], zt = zs[j], zc = zt - hs[j] / 2, zb = zt - hs[j], w = hw * sc;
                if (extend && j == a) { x -= fdx * hw; y -= fdy * hw; }
                else if (extend && j == e) { x += ldx * hw; y += ldy * hw; }
                b.Add(x, y, zt, 0, 0, 1, c);
                b.Add(x + rx * w, y + ry * w, zc, rx, ry, 0, c);
                b.Add(x, y, zb, 0, 0, -1, c);
                b.Add(x - rx * w, y - ry * w, zc, -rx, -ry, 0, c);
            }

            for (uint f = 0; f < 4; f++)
            {
                uint u = f, v = (f + 1) & 3;
                b.StripStart(b0 + u);
                for (int j = 0; j < cnt; j++)
                {
                    b.I[b.NI++] = b0 + 4 * (uint)j + u;
                    b.I[b.NI++] = b0 + 4 * (uint)j + v;
                }
            }
            Cap(b, b0, -fdx, -fdy, c);
            Cap(b, b0 + 4 * (uint)(cnt - 1), ldx, ldy, c);
        }

        static void Cap(Buf b, uint ring, double nx, double ny, Rgb c)
        {
            uint s = (uint)b.NV;
            for (uint k = 0; k < 4; k++)
            {
                var q = b.V[ring + k];
                b.Add(q.X, q.Y, q.Z, nx, ny, 0, c);
            }
            b.StripStart(s);
            b.I[b.NI++] = s;
            b.I[b.NI++] = s + 1;
            b.I[b.NI++] = s + 3;
            b.I[b.NI++] = s + 2;
        }
    }
}
