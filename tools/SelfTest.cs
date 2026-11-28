// Seamless Slicer - Automatisierter Slicing-Selbsttest
// Bauen: "%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /optimize+ /platform:x64 /out:SelfTest.exe tools\SelfTest.cs src\Slicer.cs src\Lang.cs
// Aufruf: SelfTest.exe "Test Modelle\Titan+Micro+Talon" [--all]
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using SeamlessSlicer;

static class SelfTest
{
    static Settings BaseSettings()
    {
        return new Settings
        {
            Scale = 100, ArcRes = 1, IslandBridge = 1,
            LayerH = 0.2, FirstH = 0.25, LineW = 0.6, RibW = 0.4, Flow = 100,
            RibDepth = 4, RibSpacing = 12, RibAngle = 45, MaxOverhang = 50,
            CornerCross = 1, AdaptRibCount = 1, KissStagger = 1, KissShift = 30,
            InnerRibs = 1, NearGap = 2,
            Shell = 0, ShellHoleCut = 1, ShellGrowAngle = 55, ShellLight = 0, ShellMinDepth = 0.8, ShellMidLink = 1,
            BottomLayers = 2, TopLayers = 2, Brim = 5,
            Speed = 60, RibSpeed = 50, InfillSpeed = 60, FirstSpeed = 25, TravelSpeed = 180,
            Accel = 1500, MaxFlow = 12, MinLayerTime = 6, Retract = 0.8,
            NozzleT = 220, BedT = 60, Fan = 80, FilDia = 1.75, Density = 1.24, BedX = 300, BedY = 300, BedZ = 400
        };
    }

    static Settings AutoProfile(string path, out string profName)
    {
        string fn = Path.GetFileName(path).ToLowerInvariant();
        var s = BaseSettings();
        if (fn.Contains("wing") || fn.Contains("naca") || fn.Contains("foil"))
        {
            s.Shell = 1; s.ShellHoleCut = fn.Contains("loch") ? 0 : 1;
            s.LineW = fn.Contains("wing") ? 0.5 : 0.6; s.RibW = 0.4; s.RibSpacing = 15; s.RibDepth = 4;
            profName = s.ShellHoleCut > 0.5 ? "Wing-Shell(HC)" : "Wing-Shell";
            return s;
        }
        if (fn.Contains("vtail_control") || fn.Contains("aileron") || fn.Contains("elevon"))
        {
            s.Shell = 1; s.ShellHoleCut = 1; s.LineW = fn.Contains("elevon") ? 0.6 : 0.4; s.RibW = 0.4; s.RibSpacing = 10; s.RibDepth = 3;
            profName = "Control-Shell";
            return s;
        }
        if (fn.Contains("vtail") || fn.Contains("tail"))
        {
            s.Shell = 1; s.ShellHoleCut = 1; s.LineW = fn.Contains("vert") ? 0.6 : 0.45; s.RibW = 0.4; s.RibSpacing = 12; s.RibDepth = 3;
            profName = "Tail-Shell";
            return s;
        }
        if (fn.Contains("sechseck"))
        {
            s.Shell = 1; s.ShellHoleCut = 0; s.RibSpacing = 15;
            profName = "Ring-Shell";
            return s;
        }
        if (fn.Contains("fuse"))
        {
            s.Shell = 0; s.LineW = 0.6; s.RibW = 0.4; s.RibDepth = 3.5; s.RibSpacing = 12;
            profName = "Fuse-Normal";
            return s;
        }
        if (fn.Contains("canopy") || fn.Contains("hatch2"))
        {
            s.Shell = 0; s.LineW = 0.5; s.RibW = 0.4; s.RibDepth = 3.0; s.RibSpacing = 10;
            profName = "Canopy-Normal";
            return s;
        }
        if (fn.Contains("hatch1"))
        {
            s.Shell = 1; s.ShellHoleCut = 1; s.LineW = 0.5; s.RibW = 0.4; s.RibDepth = 3.0; s.RibSpacing = 12;
            profName = "Hatch-Shell(HC)";
            return s;
        }
        if (fn.Contains("motor_mount"))
        {
            s.Shell = 0; s.LineW = 0.5; s.RibW = 0.4; s.RibDepth = 3.0; s.RibSpacing = 8; s.BottomLayers = 3; s.TopLayers = 3; s.Brim = 3;
            profName = "Mount-Normal";
            return s;
        }
        profName = "Default-Normal";
        return s;
    }

    static bool SegCross(V2 a, V2 b, V2 c, V2 d)
    {
        double d1 = (d.X - c.X) * (a.Y - c.Y) - (d.Y - c.Y) * (a.X - c.X);
        double d2 = (d.X - c.X) * (b.Y - c.Y) - (d.Y - c.Y) * (b.X - c.X);
        double d3 = (b.X - a.X) * (c.Y - a.Y) - (b.Y - a.Y) * (c.X - a.X);
        double d4 = (b.X - a.X) * (d.Y - a.Y) - (b.Y - a.Y) * (d.X - a.X);
        return ((d1 > 1e-9 && d2 < -1e-9) || (d1 < -1e-9 && d2 > 1e-9)) &&
               ((d3 > 1e-9 && d4 < -1e-9) || (d3 < -1e-9 && d4 > 1e-9));
    }

    static bool Inside(List<V2> poly, V2 p)
    {
        bool c = false;
        for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            if (((poly[i].Y > p.Y) != (poly[j].Y > p.Y)) &&
                (p.X < (poly[j].X - poly[i].X) * (p.Y - poly[i].Y) / (poly[j].Y - poly[i].Y) + poly[i].X)) c = !c;
        return c;
    }

    static double PointSegDist(V2 p, V2 a, V2 b)
    {
        V2 ab = b - a; double l2 = V2.Dot(ab, ab);
        if (l2 < 1e-18) return V2.Dist(p, a);
        double t = Math.Max(0, Math.Min(1, V2.Dot(p - a, ab) / l2));
        return V2.Dist(p, a + ab * t);
    }

    static double DistToPoly(List<V2> poly, V2 p)
    {
        double m = double.MaxValue;
        for (int i = 0; i < poly.Count; i++) { double d = PointSegDist(p, poly[i], poly[(i + 1) % poly.Count]); if (d < m) m = d; }
        return m;
    }

    static bool PointInAnyPoly(Layer L, V2 p, double tol)
    {
        if (Inside(L.Outline, p) || DistToPoly(L.Outline, p) <= tol) return true;
        foreach (var isl in L.IslandOutlines) if (Inside(isl, p) || DistToPoly(isl, p) <= tol) return true;
        return false;
    }

    static bool PointDeepInHole(Layer L, V2 p, double margin)
    {
        foreach (var h in L.Holes) if (Inside(h, p) && DistToPoly(h, p) > margin) return true;
        return false;
    }

    static int CountSelfX(List<V2> pts, bool closed)
    {
        int n = pts.Count, segs = closed ? n : n - 1;
        if (segs < 4) return 0;
        int hits = 0;
        for (int i = 0; i < segs; i++)
        {
            V2 a = pts[i], b = pts[(i + 1) % n];
            double ax0 = Math.Min(a.X, b.X), ax1 = Math.Max(a.X, b.X), ay0 = Math.Min(a.Y, b.Y), ay1 = Math.Max(a.Y, b.Y);
            for (int j = i + 2; j < segs; j++)
            {
                if (closed && i == 0 && j == segs - 1) continue;
                V2 c = pts[j], d = pts[(j + 1) % n];
                if (Math.Max(c.X, d.X) < ax0 || Math.Min(c.X, d.X) > ax1 || Math.Max(c.Y, d.Y) < ay0 || Math.Min(c.Y, d.Y) > ay1) continue;
                if (SegCross(a, b, c, d)) { hits++; if (hits >= 20) return hits; }
            }
        }
        return hits;
    }

    static int RunCase(string path, Settings s, string label)
    {
        int critical = 0;
        try
        {
            var m = Mesh.Load(path);
            Slicer.ShellRibCount = 0; Slicer.ShellShortCount = 0;
            var sw = Stopwatch.StartNew();
            var r = Slicer.Run(m, s, null);
            GStats st;
            string g = GcodeWriter.Write(r, s, out st);
            sw.Stop();

            double modelH = (m.MaxZ - m.MinZ) * (s.Scale / 100.0);
            double lastZ = r.Layers.Count > 0 ? r.Layers[r.Layers.Count - 1].Z1 : 0;
            double lostZ = modelH - lastZ;

            int nanCnt = (g.IndexOf("NaN", StringComparison.OrdinalIgnoreCase) >= 0 || g.IndexOf("Infinity", StringComparison.OrdinalIgnoreCase) >= 0) ? 1 : 0;
            int wallSelfX = 0, infOut = 0, infHole = 0, ribOut = 0, ribHole = 0, badHBr = 0, missIsl = 0, g0Spiral = 0, bigZ = 0, shellFb = 0;
            double minDZ = 0, maxDZ = 0, maxXYJump = 0;
            V2? prevEnd = null; bool prevSpiral = false;

            for (int li = 0; li < r.Layers.Count; li++)
            {
                var L = r.Layers[li];
                var off = Slicer.OffsetClean(L.Outline, s.LineW / 2);
                if (CountSelfX(off, true) > 0) wallSelfX++;
                if (L.Spiral && s.Shell > 0.5 && (L.Guide == null || L.Guide.Count == 0)) shellFb++;

                if (!L.Spiral)
                {
                    bool io = false, ih = false;
                    foreach (var stk in L.Strokes)
                    {
                        if (stk.Pts.Count < 2 || stk.Pts[0].Kind != 2) continue;
                        for (int i = 0; i < stk.Pts.Count; i++)
                        {
                            V2 p = new V2(stk.Pts[i].X, stk.Pts[i].Y);
                            if (!PointInAnyPoly(L, p, s.LineW * 0.6)) io = true;
                            if (PointDeepInHole(L, p, s.LineW * 0.6)) ih = true;
                            if (i > 0)
                            {
                                V2 mid = (p + new V2(stk.Pts[i - 1].X, stk.Pts[i - 1].Y)) * 0.5;
                                if (!PointInAnyPoly(L, mid, s.LineW * 0.6)) io = true;
                                if (PointDeepInHole(L, mid, s.LineW * 0.6)) ih = true;
                            }
                        }
                    }
                    if (io) infOut++; if (ih) infHole++;
                }
                else if (L.Strokes.Count > 0)
                {
                    var stk = L.Strokes[0];
                    if (prevSpiral && prevEnd.HasValue && stk.Pts.Count > 0)
                    {
                        double jmp = V2.Dist(prevEnd.Value, new V2(stk.Pts[0].X, stk.Pts[0].Y));
                        if (jmp > maxXYJump) maxXYJump = jmp;
                        if (jmp > 3.0) g0Spiral++;
                    }
                    if (stk.Pts.Count > 0) prevEnd = new V2(stk.Pts[stk.Pts.Count - 1].X, stk.Pts[stk.Pts.Count - 1].Y);

                    bool zBad = false, rO = false, rH = false, hBrBad = false;
                    double prevZ = L.Z0 + (L.Z1 - L.Z0) * (stk.Pts[0].F >= 0 ? stk.Pts[0].F : 0);
                    for (int i = 1; i < stk.Pts.Count; i++)
                    {
                        var a = stk.Pts[i - 1]; var b = stk.Pts[i];
                        double z = L.Z0 + (L.Z1 - L.Z0) * (b.F >= 0 ? b.F : 1);
                        double dz = z - prevZ;
                        if (!(b.Fade && b.Thin >= 0.99))
                        {
                            if (dz < minDZ) minDZ = dz; if (dz > maxDZ) maxDZ = dz;
                            if (dz < -0.10 || dz > s.LayerH * 1.25) zBad = true;
                        }
                        prevZ = z;
                        if (b.Kind == 1 && !b.Fade)
                        {
                            V2 pa = new V2(a.X, a.Y), pb = new V2(b.X, b.Y), pm = (pa + pb) * 0.5;
                            if (!PointInAnyPoly(L, pb, s.LineW * 0.6) || !PointInAnyPoly(L, pm, s.LineW * 0.6)) rO = true;
                            if (PointDeepInHole(L, pb, s.RibW * 0.6) || PointDeepInHole(L, pm, s.RibW * 0.6)) rH = true;
                            if (a.Det != b.Det && L.Holes.Count > 0)
                            {
                                double len = V2.Dist(pa, pb);
                                int ns = Math.Max(4, (int)Math.Ceiling(len / 0.4));
                                for (int q = 1; q < ns; q++)
                                {
                                    V2 pt = pa + (pb - pa) * ((double)q / ns);
                                    if ((!Inside(L.Outline, pt) && DistToPoly(L.Outline, pt) > s.LineW) || PointDeepInHole(L, pt, s.LineW))
                                    { hBrBad = true; break; }
                                }
                            }
                        }
                    }
                    if (zBad) bigZ++; if (rO) ribOut++; if (rH) ribHole++; if (hBrBad) badHBr++;

                    foreach (var isl in L.IslandOutlines)
                    {
                        var iOff = Slicer.OffsetClean(isl, s.LineW / 2);
                        if (iOff.Count < 3) continue;
                        double md = double.MaxValue;
                        V2 probe = iOff[0];
                        foreach (var p in stk.Pts) { double d = V2.Dist(probe, new V2(p.X, p.Y)); if (d < md) md = d; }
                        if (md > s.LineW * 2.5) { missIsl++; break; }
                    }
                }
                prevSpiral = L.Spiral;
            }

            var flags = new List<string>();
            if (nanCnt > 0) { flags.Add("NaN"); critical++; }
            if (wallSelfX > 0) { flags.Add("WallSelfX=" + wallSelfX); critical++; }
            if (infOut > 0) { flags.Add("InfOut=" + infOut); critical++; }
            if (infHole > 0) { flags.Add("InfHole=" + infHole); critical++; }
            if (badHBr > 0) { flags.Add("BadHoleBr=" + badHBr); critical++; }
            if (ribOut > 0) { flags.Add("RibOut=" + ribOut); critical++; }
            if (ribHole > 0) flags.Add("RibInHole=" + ribHole);
            if (missIsl > 0) { flags.Add("MissIsl=" + missIsl); critical++; }
            if (bigZ > 0) { flags.Add(string.Format("BigZ={0}({1:F2}..{2:F2})", bigZ, minDZ, maxDZ)); critical++; }
            if (g0Spiral > 0) flags.Add(string.Format("G0={0}({1:F1}mm)", g0Spiral, maxXYJump));
            if (shellFb > 0) flags.Add("ShellFB=" + shellFb);
            if (lostZ > s.LayerH * 2.0) flags.Add(string.Format("lostZ={0:F2}", lostZ));

            Console.WriteLine("  {0,-38} {1,-14} L={2,4} {3,5:F1}g {4,5}ms | {5}",
                label, s.Shell > 0.5 ? (s.ShellHoleCut > 0.5 ? "Shell(HC)" : "Shell") : "Normal",
                r.Layers.Count, st.Grams, sw.ElapsedMilliseconds,
                flags.Count == 0 ? "OK" : string.Join(" | ", flags));
        }
        catch (Exception ex)
        {
            Console.WriteLine("  {0,-38} EXCEPTION: {1}", label, ex.Message);
            critical++;
        }
        return critical;
    }

    static int Main(string[] args)
    {
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        string target = args.Length > 0 ? args[0] : @"Test Modelle\Titan+Micro+Talon";
        bool recursive = args.Contains("--all");
        var files = Directory.GetFiles(target, "*.stl", recursive ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly)
            .OrderBy(f =>
            {
                var p = Path.GetFileName(f).Split('_'); int n;
                return (p.Length >= 2 && int.TryParse(p[1], out n)) ? n : 999;
            }).ThenBy(f => f).ToArray();

        Console.WriteLine("=== Seamless Slicer Selbsttest ({0} Modelle aus \"{1}\") ===\n", files.Length, target);
        int totalCrit = 0;
        var totalSw = Stopwatch.StartNew();
        foreach (var f in files)
        {
            string pn; var s = AutoProfile(f, out pn);
            string rel = f.StartsWith(target) ? f.Substring(target.Length).TrimStart('\\', '/') : Path.GetFileName(f);
            totalCrit += RunCase(f, s, rel);
        }
        totalSw.Stop();
        Console.WriteLine("\nGesamtzeit: {0:F1} s | Kritische Auffälligkeiten: {1}", totalSw.Elapsed.TotalSeconds, totalCrit);
        return totalCrit > 0 ? 1 : 0;
    }
}
