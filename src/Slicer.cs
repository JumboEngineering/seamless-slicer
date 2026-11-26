// Seamless Slicer - Kern: STL laden, schneiden, Kreuzrippen, Spiral-G-Code
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace SeamlessSlicer
{
    public struct V2
    {
        public double X, Y;
        public V2(double x, double y) { X = x; Y = y; }
        public static V2 operator +(V2 a, V2 b) { return new V2(a.X + b.X, a.Y + b.Y); }
        public static V2 operator -(V2 a, V2 b) { return new V2(a.X - b.X, a.Y - b.Y); }
        public static V2 operator *(V2 a, double s) { return new V2(a.X * s, a.Y * s); }
        public double Len { get { return Math.Sqrt(X * X + Y * Y); } }
        public static double Dot(V2 a, V2 b) { return a.X * b.X + a.Y * b.Y; }
        public static double Dist(V2 a, V2 b) { double dx = a.X - b.X, dy = a.Y - b.Y; return Math.Sqrt(dx * dx + dy * dy); }
        public V2 Norm() { double l = Len; return l < 1e-12 ? new V2(0, 0) : new V2(X / l, Y / l); }
        public V2 LeftNormal() { V2 n = Norm(); return new V2(-n.Y, n.X); }
    }

    /// <summary>Pfadpunkt. Kind: 0 = Wand, 1 = Rippe, 2 = Boden-Füllung, 3 = Brim</summary>
    public struct PP
    {
        public double X, Y; public byte Kind;
        /// <summary>Anteil der Schichthöhe (0..1) in der Spirale; &lt; 0 = aus der Pfadlänge berechnen</summary>
        public double F;
        /// <summary>Auslaufrunde: um diesen Anteil dünner als eine Schicht (0 = volle Schicht, 1 = nichts)</summary>
        public double Thin;
        /// <summary>gehört zu einem Abstecher (Loch oder weiteres Teil), nicht zur Hauptwand</summary>
        public bool Det;
        /// <summary>gehört zur flachen Auslaufrunde (liegt auf der Spiralrunde derselben Schicht)</summary>
        public bool Fade;
        public PP(double x, double y, byte k) { X = x; Y = y; Kind = k; F = -1; Thin = 0; Det = false; Fade = false; }
        public PP(V2 p, byte k) { X = p.X; Y = p.Y; Kind = k; F = -1; Thin = 0; Det = false; Fade = false; }
        public PP(V2 p, byte k, double f) { X = p.X; Y = p.Y; Kind = k; F = f; Thin = 0; Det = false; Fade = false; }
    }

    public class Stroke { public List<PP> Pts = new List<PP>(); }

    public class Layer
    {
        public double Z0, Z1;
        public bool Spiral;
        public List<Stroke> Strokes = new List<Stroke>();
        public List<V2> Outline;
        public List<List<V2>> Holes = new List<List<V2>>();
        public int Islands;
        public int Ribs;
        public List<V2> Guide;   // Schalenmodus: Mittellinie (nur Anzeige, wird nicht gedruckt)
        public List<List<V2>> IslandOutlines = new List<List<V2>>();   // weitere Teile (über Opferbrücke angefahren)
    }

    public class Settings
    {
        public double LayerH = 0.2, FirstH = 0.25, LineW = 0.6, RibW = 0.4, Flow = 100; // LineW = Wand, RibW = je Rippenzug
        public double RibDepth = 4, RibAngle = 45;
        public double RibSpacing = 15; // Rippenabstand: normal entlang der Wand, im Schalenmodus entlang der Mittellinie
        public double MaxOverhang = 45; // Rippen wachsen je Schicht höchstens in diesem Winkel (Grad zur Senkrechten)
        public double KissShift = 30;
        public double Shell = 0;       // 1 = Schalenmodus: Kreuzrippen rechtwinklig zur (nicht gedruckten) Mittellinie der Form
        public double ShellLight = 0;   // Schalenmodus: Rippen zwischen den Kreuzungen um so viel % kürzen (0 = immer bis zur Mitte)
        public double ShellGrowAngle = 0; // Schalenmodus: Wachstumswinkel der Rippen (° zur Senkrechten, 0 = wie MaxOverhang)
        public double ShellMinDepth = 0.4; // Schalenmodus, leichte Rippen: Mindesttiefe ab Wand-Innenseite (mm, 0 = Rippe darf ganz verschwinden)
        public double ShellHoleCut = 0;    // Schalenmodus: Löcher ohne eigene Wand, Querrippen laufen durch und sind dort nur ausgespart
        public double ShellMidLink = 1;    // Schalenmodus, leichte Rippen: Anzahl zusätzlicher Verbindungen der Wände zwischen zwei Kreuzungen (gleichmäßig verteilt)
        public double IslandBridge = 1;    // mehrere Teile je Schicht (z. B. zwei Türme): mit Opferbrücke verbinden statt nur das größte drucken
        public double ShellGrow { get { return ShellGrowAngle > 0 ? ShellGrowAngle : MaxOverhang; } }
        public double InnerRibs = 1;   // 1 = Lochwand hat eigene Rippen/Gegenrippen, 0 = Außenrippen reichen bis zur Lochwand
        public double CornerCross = 1;   // 1 = Rippen in Ecken dürfen über die Winkelhalbierende wachsen und sich berühren
        public double AdaptRibCount = 1; // 1 = bei kleiner werdendem Umfang je 2 Rippen an einer Kreuzung zu einer zusammenlegen
        public double NearGap = 2;    // Außen- und Lochrippe mit kleinerem Spalt zwischen den Spitzen werden verschweißt (0 = aus)
        public double ArcRes = 1;      // Kurven der Kontur in Schritten von höchstens so vielen Grad nachbilden (0 = aus)
        public double KissStagger = 1; // 1 = Treffpunkt wechselt je Schicht (Überlappung), 0 = immer auf der Mittellinie // Treffpunkt Außen-/Innenrippe wechselt je Schicht um ± KissShift/2 % des Abstands
        public double BottomLayers = 3, TopLayers = 0, Brim = 8;
        public double Speed = 60, RibSpeed = 45, InfillSpeed = 60, FirstSpeed = 25, TravelSpeed = 150;
        public double Accel = 1500, MaxFlow = 12, MinLayerTime = 6, Retract = 0.8;
        public double NozzleT = 205, BedT = 60, Fan = 100, FilDia = 1.75, Density = 1.24;
        public double BedX = 300, BedY = 300, BedZ = 400, Scale = 100;
        public string StartG =
            "M140 S{BED}\nM104 S{NOZZLE}\nM190 S{BED} ; erst auf Temperatur warten ...\nM109 S{NOZZLE}\nG28 ; ... dann Referenzfahrt und Proben\nM420 S1 ; gespeichertes Bett-Mesh laden\nG1 Z5 F3000\nG92 E0\n" +
            "G1 X5 Y20 Z0.3 F5000\nG1 X5 Y200 Z0.3 F1500 E15\nG1 X5.5 Y200 Z0.3 F5000\nG1 X5.5 Y20 Z0.3 F1500 E30\nG92 E0\nG1 Z2 F3000";
        public string EndG = "M104 S0\nM140 S0\nM106 S0\nG1 X10 Y290 F3000\nM84";
        public Settings Clone() { return (Settings)MemberwiseClone(); }
    }

    // ------------------------------------------------------------------ Mesh
    public class Mesh
    {
        public List<double> VX = new List<double>(), VY = new List<double>(), VZ = new List<double>();
        public List<int> T = new List<int>();
        public double MinX, MinY, MinZ, MaxX, MaxY, MaxZ;
        public int TriCount { get { return T.Count / 3; } }

        struct VKey : IEquatable<VKey>
        {
            public long A, B, C;
            public bool Equals(VKey o) { return A == o.A && B == o.B && C == o.C; }
            public override bool Equals(object o) { return o is VKey && Equals((VKey)o); }
            public override int GetHashCode() { unchecked { return (int)(A * 73856093L ^ B * 19349663L ^ C * 83492791L); } }
        }

        Dictionary<VKey, int> map = new Dictionary<VKey, int>();

        int AddVert(double x, double y, double z)
        {
            var k = new VKey { A = (long)Math.Round(x * 1e4), B = (long)Math.Round(y * 1e4), C = (long)Math.Round(z * 1e4) };
            int idx;
            if (map.TryGetValue(k, out idx)) return idx;
            idx = VX.Count; VX.Add(x); VY.Add(y); VZ.Add(z); map[k] = idx;
            return idx;
        }

        void AddTri(double[] v)
        {
            int a = AddVert(v[0], v[1], v[2]), b = AddVert(v[3], v[4], v[5]), c = AddVert(v[6], v[7], v[8]);
            if (a == b || b == c || a == c) return;
            T.Add(a); T.Add(b); T.Add(c);
        }

        public static Mesh Load(string path)
        {
            byte[] data = File.ReadAllBytes(path);
            var m = new Mesh();
            bool binary = false;
            if (data.Length >= 84)
            {
                uint n = BitConverter.ToUInt32(data, 80);
                if (84L + 50L * n == data.Length) binary = true;
            }
            var v = new double[9];
            if (binary)
            {
                uint n = BitConverter.ToUInt32(data, 80);
                for (long i = 0; i < n; i++)
                {
                    int off = (int)(84 + i * 50 + 12);
                    for (int j = 0; j < 9; j++) v[j] = BitConverter.ToSingle(data, off + j * 4);
                    m.AddTri(v);
                }
            }
            else
            {
                string text = Encoding.ASCII.GetString(data);
                string[] tok = text.Split(new char[] { ' ', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                int c = 0;
                for (int i = 0; i < tok.Length; i++)
                {
                    if (tok[i] != "vertex" || i + 3 >= tok.Length) continue;
                    for (int j = 0; j < 3; j++) v[c * 3 + j] = double.Parse(tok[i + 1 + j], NumberStyles.Float, CultureInfo.InvariantCulture);
                    i += 3; c++;
                    if (c == 3) { m.AddTri(v); c = 0; }
                }
            }
            m.map = null;
            if (m.T.Count == 0) throw new Exception(L10n.T("Die STL-Datei enthält keine Dreiecke."));
            m.ComputeBounds();
            return m;
        }

        public void ComputeBounds()
        {
            MinX = MinY = MinZ = double.MaxValue; MaxX = MaxY = MaxZ = double.MinValue;
            for (int i = 0; i < VX.Count; i++)
            {
                MinX = Math.Min(MinX, VX[i]); MaxX = Math.Max(MaxX, VX[i]);
                MinY = Math.Min(MinY, VY[i]); MaxY = Math.Max(MaxY, VY[i]);
                MinZ = Math.Min(MinZ, VZ[i]); MaxZ = Math.Max(MaxZ, VZ[i]);
            }
        }

        /// <summary>Hängt ein weiteres Netz an (z. B. mehrere Körper aus einer STEP-Datei)</summary>
        public void Append(Mesh o)
        {
            int off = VX.Count;
            VX.AddRange(o.VX); VY.AddRange(o.VY); VZ.AddRange(o.VZ);
            foreach (int t in o.T) T.Add(t + off);
            ComputeBounds();
        }
    }

    // ------------------------------------------------------------------ STEP -> STL über Bambu Studio
    public static class StepConverter
    {
        public static string FindConverter()
        {
            var cands = new List<string>();
            foreach (var pf in new[] { Environment.GetEnvironmentVariable("ProgramFiles"), Environment.GetEnvironmentVariable("ProgramFiles(x86)"),
                                       Environment.GetEnvironmentVariable("ProgramW6432") })
                if (!string.IsNullOrEmpty(pf)) cands.Add(Path.Combine(pf, "Bambu Studio", "bambu-studio.exe"));
            var local = Environment.GetEnvironmentVariable("LOCALAPPDATA");
            if (!string.IsNullOrEmpty(local)) cands.Add(Path.Combine(local, "Programs", "Bambu Studio", "bambu-studio.exe"));
            foreach (var c in cands) if (File.Exists(c)) return c;
            return null;
        }

        public static Mesh Load(string stepPath)
        {
            string exe = FindConverter();
            if (exe == null)
                throw new Exception(L10n.T("Für STEP-Dateien wird Bambu Studio benötigt (kostenlos, bambulab.com).\n" +
                                    "Es wurde nicht unter \"C:\\Program Files\\Bambu Studio\" gefunden.\n\n" +
                                    "Alternativ die Datei im CAD-Programm als STL exportieren."));
            string tmp = Path.Combine(Path.GetTempPath(), "SeamlessSlicer_step_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmp);
            try
            {
                // Kopie mit einfachem Namen (Sonderzeichen im Pfad vermeiden)
                string src = Path.Combine(tmp, "model" + Path.GetExtension(stepPath).ToLowerInvariant());
                File.Copy(stepPath, src);
                string outDir = Path.Combine(tmp, "out");
                Directory.CreateDirectory(outDir);
                var psi = new System.Diagnostics.ProcessStartInfo(exe, "--orient 0 --arrange 0 --export-stl --outputdir \"" + outDir + "\" \"" + src + "\"")
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true
                };
                using (var p = System.Diagnostics.Process.Start(psi))
                {
                    var errTask = p.StandardError.ReadToEndAsync();
                    p.StandardOutput.ReadToEnd();
                    if (!p.WaitForExit(300000)) { try { p.Kill(); } catch { } throw new Exception(L10n.T("Die STEP-Umwandlung hat zu lange gedauert.")); }
                    var stls = Directory.GetFiles(outDir, "*.stl", SearchOption.AllDirectories);
                    if (stls.Length == 0)
                        throw new Exception(L10n.F("Bambu Studio konnte die STEP-Datei nicht umwandeln.\n{0}", errTask.Result));
                    Array.Sort(stls);
                    Mesh m = null;
                    foreach (var f in stls)
                    {
                        var part = Mesh.Load(f);
                        if (m == null) m = part; else m.Append(part);
                    }
                    return m;
                }
            }
            finally
            {
                try { Directory.Delete(tmp, true); } catch { }
            }
        }
    }

    public class SliceResult
    {
        public List<Layer> Layers = new List<Layer>();
        /// <summary>Hinweise als deutsche Vorlage + Werte; als Text in der gerade eingestellten Sprache über Warnings</summary>
        public List<KeyValuePair<string, object[]>> Notes = new List<KeyValuePair<string, object[]>>();
        public void Warn(string deFormat, params object[] args) { Notes.Add(new KeyValuePair<string, object[]>(deFormat, args)); }
        public List<string> Warnings
        {
            get { var l = new List<string>(); foreach (var n in Notes) l.Add(L10n.F(n.Key, n.Value)); return l; }
        }
        public double Height, MinX, MinY, MaxX, MaxY;
        public int RibsPerFamily;
    }

    // ------------------------------------------------------------------ Slicer
    public static class Slicer
    {
        public static Action<string> Log;   // nur für Tests
        public static long ShellRibCount, ShellShortCount;   // nur für Tests: Rippen im Schalenmodus / davon gekürzt
        static double LogZ;
        public static SliceResult Run(Mesh mesh, Settings s, Action<int> progress)
        {
            var res = new SliceResult();
            double sc = s.Scale / 100.0;
            int nv = mesh.VX.Count;
            double cx = (mesh.MinX + mesh.MaxX) / 2, cy = (mesh.MinY + mesh.MaxY) / 2;
            var X = new double[nv]; var Y = new double[nv]; var Z = new double[nv];
            for (int i = 0; i < nv; i++)
            {
                X[i] = (mesh.VX[i] - cx) * sc + s.BedX / 2;
                Y[i] = (mesh.VY[i] - cy) * sc + s.BedY / 2;
                Z[i] = (mesh.VZ[i] - mesh.MinZ) * sc;
            }
            double height = (mesh.MaxZ - mesh.MinZ) * sc;
            res.Height = height;
            res.MinX = (mesh.MinX - cx) * sc + s.BedX / 2; res.MaxX = (mesh.MaxX - cx) * sc + s.BedX / 2;
            res.MinY = (mesh.MinY - cy) * sc + s.BedY / 2; res.MaxY = (mesh.MaxY - cy) * sc + s.BedY / 2;

            int nt = mesh.TriCount;
            var tzmin = new double[nt]; var tzmax = new double[nt]; var order = new int[nt];
            for (int t = 0; t < nt; t++)
            {
                double a = Z[mesh.T[3 * t]], b = Z[mesh.T[3 * t + 1]], c = Z[mesh.T[3 * t + 2]];
                tzmin[t] = Math.Min(a, Math.Min(b, c)); tzmax[t] = Math.Max(a, Math.Max(b, c)); order[t] = t;
            }
            var keys = (double[])tzmin.Clone();
            Array.Sort(keys, order);

            double w = s.LineW, h = s.LayerH;
            // Je Schicht eine Region: [0] = Außenkontur (CCW), danach Löcher (CW)
            var regions = new List<List<List<V2>>>(); var islands = new List<int>(); var z1s = new List<double>();
            var extras = new List<List<List<V2>>>();   // je Schicht: weitere getrennte Teile (Außenkonturen)
            V2? prevMainC = null;
            var active = new List<int>(); int next = 0;
            int estLayers = (int)(height / h) + 2;
            for (int k = 0; ; k++)
            {
                double z1 = k == 0 ? s.FirstH : s.FirstH + k * h;
                double zs = k == 0 ? s.FirstH * 0.5 : z1 - h * 0.5;
                if (zs >= height) break;
                while (next < nt && tzmin[order[next]] <= zs) { active.Add(order[next]); next++; }
                double zcap = zs;
                active.RemoveAll(t => tzmax[t] < zcap);
                var all = SliceIslands(active, mesh.T, X, Y, Z, nv, zs);
                if (all.Count == 0) { if (regions.Count == 0) continue; break; }
                // Hauptteil: das der vorherigen Schicht (nächster Schwerpunkt) – sonst das größte. So springt der Pfad
                // nicht zwischen zwei ähnlich großen Türmen hin und her.
                int mi = 0;
                if (prevMainC.HasValue && all.Count > 1)
                {
                    double bd = double.MaxValue;
                    for (int i = 0; i < all.Count; i++) { double d = V2.Dist(AreaCentroid(all[i][0]), prevMainC.Value); if (d < bd) { bd = d; mi = i; } }
                }
                var region = all[mi];
                var simp = new List<List<V2>>();
                for (int q = 0; q < region.Count; q++)
                {
                    var lp = Simplify(region[q], 0.01);
                    if (s.ArcRes > 0) lp = SmoothLoop(lp, s.ArcRes);   // Facetten wieder rund
                    if (lp.Count >= 3) simp.Add(lp); else if (q == 0) { simp = null; break; }
                }
                if (simp == null) { if (regions.Count == 0) continue; break; }
                // weitere Teile (Türme daneben): nur die Außenkontur, sie werden über eine Opferbrücke angefahren
                var ex = new List<List<V2>>();
                if (s.IslandBridge > 0.5)
                    for (int i = 0; i < all.Count; i++)
                    {
                        if (i == mi) continue;
                        var lp = Simplify(all[i][0], 0.01);
                        if (s.ArcRes > 0) lp = SmoothLoop(lp, s.ArcRes);
                        if (lp.Count >= 3 && Area(lp) > 2) ex.Add(lp);
                    }
                regions.Add(simp); islands.Add(all.Count); extras.Add(ex); z1s.Add(z1);
                prevMainC = AreaCentroid(simp[0]);
                if (progress != null && k % 20 == 0) progress(Math.Min(60, 60 * k / estLayers));
            }
            if (regions.Count == 0) { res.Warn("Keine Kontur gefunden – ist die STL leer oder flach?"); return res; }
            var outlines = new List<List<V2>>();
            foreach (var rg in regions) outlines.Add(rg[0]);

            // Rippenzahl je Familie aus dem mittleren Umfang
            var perims = new List<double>();
            foreach (var o in outlines) perims.Add(Perimeter(o));
            perims.Sort();
            double medP = perims[perims.Count / 2];
            double Sp = Math.Max(1, s.RibSpacing);
            int nf = Math.Max(2, (int)Math.Round(medP / Sp));
            // Rippenzahl mit der Höhe anpassen: Wird der Umfang (Konus, Pyramide, Spitze) so klein, dass die
            // Rippen deutlich enger als der Rippenabstand stehen, legen sich je zwei Rippen einer Richtung an
            // einer Kreuzung zu einer zusammen (Halbierung). Dafür wird die Grundzahl am größten Umfang
            // festgelegt und durch 2^r teilbar gemacht. Ohne nennenswerte Umfangsänderung bleibt alles wie bisher.
            // kleinster Umfang ohne einzelne Ausreißer-Schichten (z. B. ein schmaler Rest ganz oben)
            double Pmax = perims[perims.Count - 1], Pmin = perims[Math.Min(perims.Count - 1, perims.Count / 30)];
            int halvings = 0;
            if (s.AdaptRibCount > 0.5)
            {
                int n0 = Math.Max(2, (int)Math.Round(Pmax / Sp));
                while (Pmin / (n0 >> halvings) < 0.7 * Sp && (n0 >> (halvings + 1)) >= 2 && halvings < 4) halvings++;
                if (halvings > 0)
                {
                    int unit = 1 << halvings;
                    nf = Math.Max(2 * unit, (int)Math.Round((double)n0 / unit) * unit);
                }
            }
            res.RibsPerFamily = nf;

            V2 anchor = outlines[0][0];
            foreach (var p in outlines[0]) if (p.X > anchor.X || (p.X == anchor.X && p.Y > anchor.Y)) anchor = p;
            // Gibt es daneben weitere Teile (Türme), den Spiralstart auf die abgewandte Seite legen – dort, wo die
            // Opferbrücke ansetzt, darf der Start nicht liegen. Alle Schichten berücksichtigen: Teile können sich auch erst
            // weiter oben abspalten (Canopy: Seitenteile ab knapp 60 mm – die Brücke lag dort genau am Start).
            {
                var exC = new List<V2>();
                for (int k = 0; k < extras.Count; k++) foreach (var e in extras[k]) exC.Add(AreaCentroid(e));
                if (exC.Count > 0)
                {
                    double bestD = double.MinValue;
                    foreach (var p in outlines[0])
                    {
                        double dmin = double.MaxValue; foreach (var c in exC) dmin = Math.Min(dmin, V2.Dist(p, c));
                        if (dmin > bestD) { bestD = dmin; anchor = p; }
                    }
                }
            }
            V2 refPt = anchor; // fester Bezugspunkt für das Rippenmuster (bleibt über alle Schichten gleich)
            // Schalenmodus: Lage der Mittelebene einmal für das ganze Teil festlegen
            ShellGeo shellG = null; int shellHoles = 0;
            if (s.Shell > 0.5)
            {
                shellG = ShellSetup(outlines, s);
                // Spiralstart am dünneren Ende der Form (Hinterkante) – dort setzen keine Rippen an
                V2 sa0; if (ShellEnd(outlines[0], shellG, out sa0)) anchor = sa0;
                refPt = anchor;
                res.RibsPerFamily = Math.Max(1, (int)Math.Round(shellG.Len / Math.Max(1, s.RibSpacing)));
            }

            int B = (int)Math.Round(s.BottomLayers);
            int nFlat = Math.Max(1, B);
            int nTop = Math.Max(0, (int)Math.Round(s.TopLayers));
            if (nTop > 0)
            {
                // Endet das Teil oben in einer Spitze (Konus, Pyramide), schließt sich die Wand von selbst –
                // dann kein Deckel. Spitze = oberste Schicht ist schmaler als 4 Wandstärken (mind. 2 mm).
                var top0 = outlines[outlines.Count - 1];
                double tx0 = double.MaxValue, tx1 = double.MinValue, ty0 = double.MaxValue, ty1 = double.MinValue;
                foreach (var v in top0) { tx0 = Math.Min(tx0, v.X); tx1 = Math.Max(tx1, v.X); ty0 = Math.Min(ty0, v.Y); ty1 = Math.Max(ty1, v.Y); }
                if (Math.Min(tx1 - tx0, ty1 - ty0) < Math.Max(2.0, 4 * s.LineW))
                {
                    nTop = 0;
                    res.Warn("Kein Deckel: Das Teil endet oben in einer Spitze, die Wand schließt sich dort von selbst.");
                }
            }
            int multi = 0, noRib = 0, withHoles = 0, noRibHole = 0, bridged = 0;
            var islandMids = new List<V2[]>();   // je Teil der vorherigen Schicht: {Schwerpunkt, Punkt und Richtung der Brückenlinie, (Lage des Fußes ab Start, 0)}
            var detourMem = new List<double[]>(); // je Abstecher (Loch, weiteres Teil): {Mitte x, y, Höhenverschiebung}
            var bridgeMem = new List<V2[]>(); // je Loch: {Schwerpunkt, Durchbruch-Punkt auf der Außenwand}
            var ribMem = new List<RibMem>();  // Rippen der vorherigen Schicht (Überhang-Begrenzung)
            var pairMem = new List<V2>();     // Rippen der vorherigen Schicht, die ein Paar (Außen + Innen) waren
            // Wanderung des Rippenmusters als Anteil am Umfang, Schicht für Schicht aufsummiert: Je Schicht rückt
            // es um Schichthöhe x tan(Winkel) weiter, gemessen am Umfang DIESER Schicht. So bleibt der Rippenwinkel
            // auch bei kleiner werdendem Umfang (Konus, Spitze) überall gleich.
            double tanA = Math.Tan(s.RibAngle * Math.PI / 180), zPrev = 0;
            // je Rippenrichtung eine eigene Phase (Anteil am Umfang): A wandert vorwärts, B rückwärts
            double phA = 0, phB = 0;
            int nfCur = nf, nfBase = nf, pendingChange = 0, minNf = Math.Max(2, nf >> halvings);
            for (int k = 0; k < outlines.Count; k++)
            {
                var region = regions[k];
                var raw = region[0];
                // Spiralstart exakt auf die Projektion des vorherigen Starts legen (nicht auf den
                // nächsten Eckpunkt) -> kein Springen des Starts und damit des Rippenmusters
                var off = Offset(raw, w / 2);
                if (k >= nFlat)
                {
                    // Spitze: Passt keine Wandlinie mehr in die Kontur (Mittellinie kleiner als eine halbe Linienbreite
                    // oder nach innen versetzt umgeklappt), hier aufhören – sonst entsteht ein Klecks/Stern auf der Spitze.
                    double fx0 = double.MaxValue, fx1 = double.MinValue, fy0 = double.MaxValue, fy1 = double.MinValue;
                    foreach (var v in off) { fx0 = Math.Min(fx0, v.X); fx1 = Math.Max(fx1, v.X); fy0 = Math.Min(fy0, v.Y); fy1 = Math.Max(fy1, v.Y); }
                    double rx0 = double.MaxValue, rx1 = double.MinValue, ry0 = double.MaxValue, ry1 = double.MinValue;
                    foreach (var v in raw) { rx0 = Math.Min(rx0, v.X); rx1 = Math.Max(rx1, v.X); ry0 = Math.Min(ry0, v.Y); ry1 = Math.Max(ry1, v.Y); }
                    // "Umgeklappt" (breiter als die Kontur) nur bei schmalen Resten prüfen: An spitzen Ecken großer Konturen
                    // ragt die versetzte Linie leicht über die Kontur hinaus (Gehrung) – das ist keine Spitze. Früher brach
                    // dort der ganze restliche Druck ab (z. B. Canopy: Mittelteil mit spitzen unteren Ecken).
                    bool narrow = Math.Min(rx1 - rx0, ry1 - ry0) < 4 * w;
                    if (Area(off) <= 0 || Math.Min(fx1 - fx0, fy1 - fy0) < 0.5 * w || fx1 - fx0 > rx1 - rx0 + (narrow ? 0 : w)) break;
                }
                var So = ArcLengths(off);
                // Schalenmodus: Start je Schicht neu an das dünnere Ende legen (wandert mit der Form stetig mit;
                // bei bloßer Projektion rutschte er bei gepfeilten/kürzer werdenden Teilen zwischen die Rippen)
                if (shellG != null && !shellG.RingSeam.HasValue)   // Ring: Start bleibt neben dem Kanal zum Loch
                {
                    V2 sa1;
                    if (ShellEnd(off, shellG, out sa1))
                    {
                        // große Sprünge über mehrere Schichten verteilen: höchstens ~eine Linienbreite je Schicht, gemessen
                        // entlang der Wand (jede Verschiebung des Starts hinterlässt einen so breiten Streifen mit einer
                        // Stufe; als Luftlinie gemessen rutschte der Start an spitzen Ecken weiter um die Ecke herum)
                        double Pq = So[off.Count], s0 = ProjectArc(off, So, anchor), s1 = ProjectArc(off, So, sa1);
                        double ds = Mod(s1 - s0 + Pq / 2, Pq) - Pq / 2;
                        ds = Math.Max(-0.5, Math.Min(0.5, ds));
                        V2 an1, nn1; PointAt(off, So, Mod(s0 + ds, Pq), out an1, out nn1); anchor = an1;
                    }
                }
                // Brückenlinien der weiteren Teile: die der Schicht darunter behalten, solange sie passt; sonst vorausschauend
                // neu planen. Das geschieht vor dem Festlegen des Spiralstarts – der weicht danach den Brücken aus.
                var planM = new List<V2?>(); var planD = new List<V2?>(); var planSide = new List<double>(); var planWall = new List<List<V2>>();
                {
                    double marginK = s.RibW / 2 + 0.1;
                    foreach (var isRaw in extras[k])
                    {
                        V2 ic = AreaCentroid(isRaw); V2? lm = null, ld = null; double side = -1, bd = 20;
                        foreach (var m in islandMids) { double d = V2.Dist(m[0], ic); if (d < bd) { bd = d; lm = m[1]; ld = m[2]; side = m.Length > 3 ? m[3].X : -1; } }
                        var iclK = Offset(isRaw, w / 2);
                        if (iclK.Count >= 3 && Area(iclK) > 0)
                        {
                            var Sik = ArcLengths(iclK);
                            V2 t1, t2;
                            if (ShortestLink(off, So, iclK, 0, lm, out t1, out t2))
                            {
                                double maxLenNow = 1.5 * V2.Dist(t1, t2) + 4;
                                Func<V2, V2, bool> okNow = (M, d) => BridgeLineOk(off, So, iclK, Sik, M, d, marginK, maxLenNow);
                                if (!(lm.HasValue && okNow(lm.Value, ld.Value)))
                                {
                                    var pl = PlanBridgeLine(k, ic, t1, t2, okNow, regions, extras, w, marginK, shellG != null ? shellG.U : new V2(1, 0));
                                    if (pl != null) { lm = pl[0]; ld = pl[1]; } else { lm = null; ld = null; }
                                }
                            }
                            else { lm = null; ld = null; }
                        }
                        planM.Add(lm); planD.Add(ld); planSide.Add(side); planWall.Add(iclK);
                    }
                }
                // Der Spiralstart weicht den Opferbrücken aus (nicht umgekehrt): Liegt der Fuß einer Brückenlinie näher als
                // ~1,7 mm am Start, wird der Start so weit weggeschoben – und zwar auf der Seite, auf der er in der Schicht
                // darunter lag (springt der Start über den Fuß, ändert sich dort die Höhe der Wand um eine Schicht).
                // Sonst müsste die Brücke neu geplant werden und spränge (Schalenmodus: der Start wandert dort mit dem
                // dünneren Ende hin und her).
                if (extras[k].Count > 0)
                {
                    double Po = So[off.Count], sa = ProjectArc(off, So, anchor);
                    double clear = s.RibW / 2 + Math.Max(0.3, s.RibW) + s.RibW / 2 + 0.1 + 0.8;
                    for (int i = 0; i < extras[k].Count; i++)
                    {
                        if (!planM[i].HasValue || planWall[i].Count < 3) continue;
                        V2 f1, f2;
                        if (!GapOnLine(off, planWall[i], planM[i].Value, planD[i].Value, out f1, out f2)) continue;
                        double sf = ProjectArc(off, So, f1), df = Mod(sf - sa, Po), near = 5;
                        bool after = planSide[i] >= 0 ? planSide[i] < 0.5 : df < Po / 2;   // Fuß lag hinter dem Start
                        if (after) { if (df < clear || Po - df < near) sa = sf - clear; }   // Start davor legen
                        else { if (Po - df < clear || df < near) sa = sf + clear; }         // Start dahinter legen
                    }
                    V2 an, nn0; PointAt(off, So, Mod(sa, Po), out an, out nn0); anchor = an;
                }
                var cl = RotateAtArc(off, So, ProjectArc(off, So, anchor));
                anchor = cl[0];
                double Pk = Math.Max(1e-6, So[off.Count]);
                double qPrev = (phA + phB) * nfCur - 0.5;
                double dPh = (z1s[k] - zPrev) * tanA / Pk; zPrev = z1s[k];
                phA += dPh; phB += dPh;
                if (halvings > 0)
                {
                    // gewünschte Änderung (mit Hysterese): halbieren, wenn deutlich zu eng; verdoppeln, wenn wieder weit
                    if (Pk / nfCur < 0.7 * Sp && nfCur % 2 == 0 && nfCur / 2 >= minNf) pendingChange = -1;
                    else if (Pk / (2.0 * nfCur) > 0.85 * Sp && nfCur * 2 <= nfBase) pendingChange = +1;
                    else pendingChange = 0;
                    // Wechsel nur direkt nach einer Kreuzung, an der jede Kreuzung eine gerade und eine ungerade
                    // Rippe verbindet: Dort endet die eine (bzw. beginnt die neue) genau im Kreuzungspunkt.
                    double qNow = (phA + phB) * nfCur - 0.5;
                    long mCross = (long)Math.Floor(qNow);
                    if (pendingChange != 0 && mCross > (long)Math.Floor(qPrev) && ((mCross % 2) + 2) % 2 == 1)
                    {
                        if (pendingChange < 0) { nfCur /= 2; phB += 0.25 / nfCur; }     // je 2 Rippen -> 1
                        else { phB -= 0.25 / nfCur; nfCur *= 2; }                       // 1 Rippe teilt sich in 2
                        pendingChange = 0;
                    }
                }
                var holeCl = new List<List<V2>>();
                for (int q = 1; q < region.Count; q++) holeCl.Add(Offset(region[q], w / 2)); // CW -> in das Material
                var L = new Layer { Z1 = z1s[k], Outline = raw, Islands = islands[k] };
                for (int q = 1; q < region.Count; q++) L.Holes.Add(region[q]);
                if (islands[k] > 1) multi++;
                // weitere Teile dieser Schicht: Opferbrücke + Wand (+ Rippen in der Spirale) je Teil
                bool spiralNow = !(k < nFlat || (k >= nFlat && k >= outlines.Count - nTop)) || B == 0;
                var links = new List<IslandLink>(); var linkMids = new List<V2>();
                // Überhang-Begrenzung wie bei der Hauptwand: nicht in der ersten Spiralschicht über dem Boden
                List<RibMem> prevForIslands = (k > nFlat || (B == 0 && k > 0)) ? new List<RibMem>(ribMem) : null;
                // Spiralschicht jetzt / in der nächsten Schicht? (wie unten: Boden und Deckel sind flach)
                Func<int, bool> isSpiral = kk => kk < outlines.Count && !(kk < nFlat || (kk >= nFlat && kk >= outlines.Count - nTop));
                bool curSpiral = isSpiral(k);
                int pIdx = 0;
                foreach (var isRaw in extras[k])
                {
                    L.IslandOutlines.Add(isRaw);
                    V2 ic = AreaCentroid(isRaw);
                    V2? lm = planM[pIdx], ld = planD[pIdx]; pIdx++;   // geplante Brückenlinie (siehe oben)
                    // oberste Spiralschicht dieses Teils (darüber kein Teil mehr bzw. flacher Deckel): flach auslaufen lassen
                    bool lastI = false;
                    if (curSpiral)
                    {
                        lastI = true;
                        if (isSpiral(k + 1))
                            foreach (var nx in extras[k + 1])
                            {
                                if (V2.Dist(AreaCentroid(nx), ic) > 20) continue;
                                var on = Offset(nx, w / 2);
                                if (on.Count >= 3 && Area(on) > 0) { lastI = false; break; }
                            }
                    }
                    var lk = MakeIslandLink(cl, isRaw, L.Z1, s, lm, ld, prevForIslands, spiralNow, lastI);
                    if (lk != null)
                    {
                        // Linie für die nächste Schicht: die geplante, sonst die tatsächlich gedruckte
                        links.Add(lk); linkMids.Add(ic);
                        linkMids.Add(lm ?? (lk.Foot1 + lk.Foot2) * 0.5); linkMids.Add(ld ?? (lk.Foot2 - lk.Foot1).Norm());
                        var Sl = ArcLengths(cl);
                        linkMids.Add(new V2(ProjectArc(cl, Sl, lk.Foot1) / Sl[cl.Count], 0));   // Lage des Fußes ab dem Spiralstart (Anteil)
                    }
                }
                islandMids.Clear();
                for (int i = 0; i + 3 < linkMids.Count; i += 4) islandMids.Add(new[] { linkMids[i], linkMids[i + 1], linkMids[i + 2], linkMids[i + 3] });
                if (links.Count > 0) bridged++;
                var extraBr = new List<Bridge>(); foreach (var lk in links) extraBr.Add(lk.Br);
                if (region.Count > 1) withHoles++;
                // Deckel: die letzten Schichten wieder flach und geschlossen (Wand + Füllung)
                bool top = k >= nFlat && k >= outlines.Count - nTop;
                if (k < nFlat || top)
                {
                    L.Spiral = false; L.Z0 = L.Z1;
                    if (k == 0)
                    {
                        double brimStep = s.ArcRes > 0 ? Math.Max(2, s.ArcRes) : 10;
                        // Mehrere Teile: Brim-Linien nur so viele, dass sich die Brims benachbarter Teile nicht überlappen
                        int nBrim = (int)Math.Round(s.Brim);
                        var parts = new List<List<V2>> { raw }; parts.AddRange(extras[k]);
                        for (int a = 0; a < parts.Count; a++)
                            for (int b2 = a + 1; b2 < parts.Count; b2++)
                            {
                                double gap = double.MaxValue;
                                foreach (var p in parts[b2]) gap = Math.Min(gap, DistToLoop(parts[a], p));
                                nBrim = Math.Min(nBrim, (int)Math.Floor(gap / (2 * w)));
                            }
                        nBrim = Math.Max(0, nBrim);
                        foreach (var part in parts)
                            for (int i = nBrim; i >= 1; i--)
                            {
                                var bl = RotateToNearest(CleanOffset(OffsetOutRound(part, w / 2 + (i - 1) * w, brimStep), part, w / 2 + (i - 1) * w), anchor);
                                L.Strokes.Add(ClosedStroke(bl, 3));
                            }
                        // Brim auch in Löchern: Lochkontur (CW) in das Loch hinein versetzen, nur so viele
                        // Linien wie hineinpassen; von der Lochmitte zur Wand hin drucken
                        for (int q = 1; q < region.Count; q++)
                        {
                            var hole = region[q];
                            double minX = double.MaxValue, maxX = double.MinValue, minY = double.MaxValue, maxY = double.MinValue;
                            foreach (var v in hole) { minX = Math.Min(minX, v.X); maxX = Math.Max(maxX, v.X); minY = Math.Min(minY, v.Y); maxY = Math.Max(maxY, v.Y); }
                            double maxOff = 0.45 * Math.Min(maxX - minX, maxY - minY);
                            var loops = new List<List<V2>>();
                            for (int i = 1; i <= (int)Math.Round(s.Brim); i++)
                            {
                                double hOff = w / 2 + (i - 1) * w;
                                if (hOff > maxOff) break;
                                var bl = CleanOffset(OffsetOutRound(hole, hOff, brimStep), hole, hOff);
                                if (bl.Count < 3 || Area(bl) > -1) break;   // Loch zu klein / Linie kollabiert
                                loops.Add(bl);
                            }
                            for (int i = loops.Count - 1; i >= 0; i--) L.Strokes.Add(ClosedStroke(loops[i], 3));
                        }
                    }
                    if (B == 0 && !top)
                    {
                        // ohne Boden: erste Schicht liegt direkt auf der Druckplatte -> Rippen gleich in
                        // voller Länge (flach gedruckt, gleicher Pfad wie die Spirale darüber)
                        int placed0 = 0;
                        ShellZone zn0 = null;
                        Stroke st0 = shellG != null ? SpiralShell(cl, holeCl, region, L.Z1, s, shellG, ribMem, false, L, out placed0, out zn0, extraBr) : null;
                        if (st0 != null && shellG != null && shellG.RingSeam.HasValue) anchor = shellG.RingSeam.Value;
                        if (st0 == null) st0 = SpiralLayer(cl, holeCl, region, L.Z1, nfCur, s, bridgeMem, refPt, phA, phB, ribMem, pairMem, false, out placed0, extraBr, zn0);
                        L.Strokes.Add(st0);
                        L.Ribs = placed0;
                        foreach (var lk in links) ribMem.AddRange(lk.Mem);
                    }
                    else
                    {
                        L.Strokes.Add(ClosedStroke(cl, 0));
                        foreach (var hc in holeCl) L.Strokes.Add(ClosedStroke(hc, 0));
                        // weitere Teile: Wand und Opferbrücke (als Wand aus 2 Zügen bis zur nächsten Schicht hochgezogen)
                        foreach (var lk in links) { L.Strokes.Add(lk.FlatWall); L.Strokes.Add(lk.FlatBridge); }
                        if (k < B || top)
                        {
                            var lastW = L.Strokes[L.Strokes.Count - 1].Pts; var lp0 = lastW[lastW.Count - 1];
                            L.Strokes.AddRange(Infill(region, w, (k % 2 == 0) ? 45 : -45, new V2(lp0.X, lp0.Y)));
                            foreach (var isRaw in extras[k])
                                L.Strokes.AddRange(Infill(new List<List<V2>> { isRaw }, w, (k % 2 == 0) ? 45 : -45));
                        }
                    }
                }
                else
                {
                    L.Spiral = true; L.Z0 = L.Z1 - h;
                    int placed;
                    // erste Spiralschicht über geschlossenem Boden: Rippen sofort voll (Boden stützt)
                    bool limit = !(k == nFlat && B > 0);
                    Stroke st = null; placed = 0; ShellZone zone = null;
                    if (shellG != null)
                    {
                        st = SpiralShell(cl, holeCl, region, L.Z1, s, shellG, ribMem, limit, L, out placed, out zone, extraBr);
                        if (st == null && zone == null) shellHoles++;
                        if (st != null && shellG.RingSeam.HasValue) anchor = shellG.RingSeam.Value;
                    }
                    if (st == null) st = SpiralLayer(cl, holeCl, region, L.Z1, nfCur, s, bridgeMem, refPt, phA, phB, ribMem, pairMem, limit, out placed, extraBr, zone);
                    foreach (var lk in links) { ribMem.AddRange(lk.Mem); placed += lk.Placed; }
                    L.Ribs = placed;
                    if (placed == 0 && s.RibDepth >= s.LineW / 2 + s.RibW) { if (holeCl.Count > 0) noRibHole++; else noRib++; }
                    // Löcher und weitere Teile genau eine Schicht über ihre Wand darunter setzen (nur über einer Spiralschicht)
                    bool belowSpiral = res.Layers.Count > 0 && res.Layers[res.Layers.Count - 1].Spiral;
                    if (belowSpiral) AlignDetours(st, WallHeights(res.Layers[res.Layers.Count - 1]), L.Z0, h, detourMem);
                    else detourMem.Clear();
                    L.Strokes.Add(st);
                }
                res.Layers.Add(L);
                if (progress != null && k % 20 == 0) progress(60 + 40 * k / outlines.Count);
            }

            // Oberste Spiralschicht (danach Deckel oder Ende): flache Auslaufrunde, damit oben keine Stufe bleibt
            for (int i = res.Layers.Count - 1; i >= 0; i--)
                if (res.Layers[i].Spiral)
                {
                    if (res.Layers[i].Strokes.Count > 0) { InsertDetourFades(res.Layers[i].Strokes[0]); AppendFade(res.Layers[i].Strokes[0]); }
                    break;
                }

            if (shellHoles > 0) res.Warn("Schalenmodus: {0} Spiral-Schichten sind nicht länglich genug für eine durchgehende Mittellinie (bei Löchern: zu wenig Platz zwischen den Löchern) – dort werden normale Kreuzrippen gedruckt.", shellHoles);
            if (bridged > 0) res.Warn("{0} Schichten bestehen aus mehreren getrennten Teilen – sie werden mit einer Opferbrücke verbunden (nach dem Druck abtrennen).", bridged);
            if (multi > bridged) res.Warn("{0} Schichten bestehen aus mehreren getrennten Teilen. Im Vasenmodus wird nur das größte Teil (mit seinen Löchern) gedruckt.", multi - bridged);
            if (noRibHole > 0) res.Warn("{0} Schichten mit Loch haben keine verbindende Rippe: Die Rippentiefe reicht nicht bis zur Mitte zwischen Außen- und Lochwand. Rippentiefe auf mindestens den halben Wandabstand erhöhen.", noRibHole);
            if (noRib > 0) res.Warn("{0} Spiral-Schichten haben keine Rippe (Teil dort zu schmal für die Rippentiefe).", noRib);
            if (res.MinX < 0 || res.MinY < 0 || res.MaxX > s.BedX || res.MaxY > s.BedY) res.Warn("Das Teil ragt über das Druckbett hinaus.");
            if (height > s.BedZ) res.Warn("Das Teil ist höher als der Bauraum.");
            return res;
        }

        // ---------------- Schnitt einer Ebene
        static void Link(Dictionary<long, long[]> adj, long a, long b)
        {
            long[] arr;
            if (!adj.TryGetValue(a, out arr)) { arr = new long[] { -1, -1 }; adj[a] = arr; }
            if (arr[0] == -1) arr[0] = b;
            else if (arr[1] == -1 && arr[0] != b) arr[1] = b;
        }

        /// <summary>Schnitt: alle getrennten Teile, je Teil [Außenkontur (CCW), Löcher (CW)…], größtes zuerst.
        /// Inseln in Löchern (Teil im Loch eines anderen) werden ignoriert.</summary>
        static List<List<List<V2>>> SliceIslands(List<int> tris, List<int> T, double[] X, double[] Y, double[] Z, long nv, double z)
        {
            List<List<V2>> loops;
            var biggest = SliceLoops(tris, T, X, Y, Z, nv, z, out loops);
            var res = new List<List<List<V2>>>();
            if (biggest == null) return res;
            var outers = new List<List<V2>>(); var holes = new List<List<V2>>();
            foreach (var lp in loops)
            {
                if (Math.Abs(Area(lp)) <= 1) continue;
                // Tiefe der Verschachtelung: gerade = Außenkontur eines Teils, ungerade = Loch
                int depth = 0;
                foreach (var other in loops)
                    if (!ReferenceEquals(other, lp) && Math.Abs(Area(other)) > Math.Abs(Area(lp)) && Inside(other, lp[0])) depth++;
                if (depth == 0) { if (Area(lp) < 0) lp.Reverse(); outers.Add(lp); }
                else if (depth == 1) { if (Area(lp) > 0) lp.Reverse(); holes.Add(lp); }
            }
            outers.Sort((a, b) => Math.Abs(Area(b)).CompareTo(Math.Abs(Area(a))));
            foreach (var o in outers)
            {
                var rg = new List<List<V2>> { o };
                foreach (var hl in holes) if (Inside(o, hl[0])) rg.Add(hl);
                res.Add(rg);
            }
            return res;
        }

        /// <summary>Schnitt: größte Außenkontur (CCW) und alle Löcher darin (CW). islands = Zahl getrennter Teile.</summary>
        static List<List<V2>> SliceRegion(List<int> tris, List<int> T, double[] X, double[] Y, double[] Z, long nv, double z, out int islands)
        {
            List<List<V2>> loops;
            var outer = SliceLoops(tris, T, X, Y, Z, nv, z, out loops);
            islands = 0;
            if (outer == null) return null;
            if (Area(outer) < 0) outer.Reverse();
            var res = new List<List<V2>> { outer };
            foreach (var lp in loops)
            {
                if (ReferenceEquals(lp, outer) || Math.Abs(Area(lp)) <= 1) continue;
                if (Inside(outer, lp[0]))
                {
                    if (Area(lp) > 0) lp.Reverse(); // Loch im Uhrzeigersinn
                    // Inseln in Löchern (Loch im Loch) werden ignoriert
                    bool nested = false;
                    foreach (var other in loops)
                        if (!ReferenceEquals(other, lp) && !ReferenceEquals(other, outer) && Math.Abs(Area(other)) > Math.Abs(Area(lp)) && Inside(other, lp[0])) nested = true;
                    if (!nested) res.Add(lp);
                }
                else islands++;
            }
            islands++;
            return res;
        }

        static List<V2> SliceLoops(List<int> tris, List<int> T, double[] X, double[] Y, double[] Z, long nv, double z, out List<List<V2>> all)
        {
            all = new List<List<V2>>();
            var pts = new Dictionary<long, V2>();
            var adj = new Dictionary<long, long[]>();
            foreach (int t in tris)
            {
                int[] vs = { T[3 * t], T[3 * t + 1], T[3 * t + 2] };
                long k1 = -1, k2 = -1; V2 p1 = new V2(), p2 = new V2(); int found = 0;
                for (int e = 0; e < 3; e++)
                {
                    int u = vs[e], v = vs[(e + 1) % 3];
                    bool au = Z[u] > z, av = Z[v] > z;
                    if (au == av) continue;
                    double tt = (z - Z[u]) / (Z[v] - Z[u]);
                    var p = new V2(X[u] + (X[v] - X[u]) * tt, Y[u] + (Y[v] - Y[u]) * tt);
                    long key = u < v ? u * nv + v : v * nv + u;
                    if (found == 0) { k1 = key; p1 = p; } else { k2 = key; p2 = p; }
                    found++;
                }
                if (found != 2) continue;
                pts[k1] = p1; pts[k2] = p2;
                Link(adj, k1, k2); Link(adj, k2, k1);
            }
            var visited = new HashSet<long>();
            List<V2> best = null; double bestA = 0;
            foreach (var start in adj.Keys)
            {
                if (visited.Contains(start)) continue;
                var loop = new List<V2>();
                long prev = -1, cur = start;
                while (true)
                {
                    visited.Add(cur); loop.Add(pts[cur]);
                    long[] nb = adj[cur];
                    long nxt = nb[0] != prev ? nb[0] : nb[1];
                    if (nxt == -1 || nxt == start || visited.Contains(nxt)) break;
                    prev = cur; cur = nxt;
                }
                if (loop.Count < 3) continue;
                all.Add(loop);
                double a = Area(loop);
                if (Math.Abs(a) > bestA) { bestA = Math.Abs(a); best = loop; }
            }
            return best;
        }

        // ---------------- Polygon-Hilfen
        public static double Area(List<V2> p)
        {
            double a = 0;
            for (int i = 0, j = p.Count - 1; i < p.Count; j = i++) a += p[j].X * p[i].Y - p[i].X * p[j].Y;
            return a / 2;
        }

        public static double Perimeter(List<V2> p)
        {
            double l = 0;
            for (int i = 0; i < p.Count; i++) l += V2.Dist(p[i], p[(i + 1) % p.Count]);
            return l;
        }

        static double PointLineDist(V2 p, V2 a, V2 b)
        {
            V2 ab = b - a; double l2 = V2.Dot(ab, ab);
            if (l2 < 1e-18) return V2.Dist(p, a);
            double t = Math.Max(0, Math.Min(1, V2.Dot(p - a, ab) / l2));
            return V2.Dist(p, a + ab * t);
        }

        static List<V2> Simplify(List<V2> p, double tol)
        {
            var d = new List<V2>();
            foreach (var q in p) if (d.Count == 0 || V2.Dist(d[d.Count - 1], q) > 0.03) d.Add(q);
            if (d.Count > 3 && V2.Dist(d[0], d[d.Count - 1]) < 0.03) d.RemoveAt(d.Count - 1);
            if (d.Count < 4) return d;
            var o = new List<V2> { d[0] };
            for (int i = 1; i < d.Count; i++)
            {
                V2 nxt = d[(i + 1) % d.Count];
                if (PointLineDist(d[i], o[o.Count - 1], nxt) > tol) o.Add(d[i]);
            }
            return o;
        }

        /// <summary>Facettierte Kurven (STL/STEP-Dreiecke) wieder rund machen: Kanten, die zu einer Kurve
        /// gehören, werden durch einen Bogen (kubische Bézierkurve mit Kreistangenten) ersetzt und in
        /// Schritten von höchstens stepDeg Grad neu abgetastet. Echte Ecken (Knick &gt; 30°) und lange
        /// gerade Kanten bleiben unverändert. Die Punkte der Facetten liegen auf der echten Fläche und
        /// bleiben erhalten.</summary>
        static List<V2> SmoothLoop(List<V2> p, double stepDeg)
        {
            int n = p.Count;
            if (stepDeg <= 0 || n < 4) return p;
            double cornerCos = Math.Cos(30 * Math.PI / 180), step = stepDeg * Math.PI / 180, minSeg = 0.2;
            var L = new double[n]; var d = new V2[n];             // Kante i: p[i] -> p[i+1]
            for (int i = 0; i < n; i++) { V2 e = p[(i + 1) % n] - p[i]; L[i] = e.Len; d[i] = e.Norm(); }
            var corner = new bool[n];                              // Ecke an Punkt i
            for (int i = 0; i < n; i++) corner[i] = V2.Dot(d[(i - 1 + n) % n], d[i]) < cornerCos;
            // gerade Kante: deutlich länger als die Nachbarkanten (eine Kurve wäre feiner unterteilt)
            var straight = new bool[n];
            for (int i = 0; i < n; i++)
            {
                double lp = L[(i - 1 + n) % n], ln = L[(i + 1) % n];
                bool cp = corner[i], cn = corner[(i + 1) % n];
                // kürzere Nachbarkante als Maßstab: Eine gerade Seite, die (fast gerade) in zwei lange Stücke geteilt
                // ankommt, bleibt so gerade, statt neben einem kurzen Bogenstück zu einer Kurve verbogen zu werden
                double nb = cp && cn ? double.MaxValue : cp ? ln : cn ? lp : Math.Min(lp, ln);
                straight[i] = (cp && cn) || L[i] > 3 * nb;
                // lange Kante, deren Nachbar ebenfalls lang und fast in einer Linie ist: gerade
                if (!straight[i] && L[i] > 5)
                {
                    int ip2 = (i - 1 + n) % n, in2 = (i + 1) % n;
                    if ((lp > 5 && V2.Dot(d[ip2], d[i]) > Math.Cos(0.5 * Math.PI / 180)) || (ln > 5 && V2.Dot(d[i], d[in2]) > Math.Cos(0.5 * Math.PI / 180))) straight[i] = true;
                }
            }
            // Tangente des Kreises durch drei Punkte (a, b, c) im Punkt 'at', in Richtung 'fallback'
            Func<V2, V2, V2, V2, V2, V2> circTan = (a, b, c, at, fallback) =>
            {
                V2 ab = b - a, ac = c - a; double den = 2 * (ab.X * ac.Y - ab.Y * ac.X);
                if (Math.Abs(den) < 1e-12) return fallback;
                double a2 = V2.Dot(ab, ab), c2 = V2.Dot(ac, ac);
                V2 o = a + new V2((ac.Y * a2 - ab.Y * c2) / den, (ab.X * c2 - ac.X * a2) / den);
                V2 r = at - o; V2 t = new V2(-r.Y, r.X).Norm();
                return V2.Dot(t, fallback) < 0 ? t * -1 : t;
            };
            var o2 = new List<V2>(n * 4);
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n, ip = (i - 1 + n) % n, jn = (j + 1) % n;
                V2 P0 = p[i], P3 = p[j];
                o2.Add(P0);
                if (straight[i] || L[i] < 2 * minSeg) continue;
                // Tangente am Anfang: an einer Ecke bzw. neben einer Geraden aus der Kurve selbst
                if (corner[i] && (corner[j] || straight[j])) continue;
                if (corner[j] && straight[ip]) continue;
                V2 t0, t1;
                if (corner[i]) t0 = circTan(p[i], p[j], p[jn], p[i], d[i]);         // Kreis durch i, j, j+1
                else if (straight[ip]) t0 = d[ip];                                   // tangential an die Gerade
                else t0 = circTan(p[ip], p[i], p[j], p[i], d[i]);
                if (corner[j]) t1 = circTan(p[ip], p[i], p[j], p[j], d[i]);         // Kreis durch i-1, i, j
                else if (straight[j]) t1 = d[j];
                else t1 = circTan(p[i], p[j], p[jn], p[j], d[i]);
                double a0 = Math.Atan2(d[i].X * t0.Y - d[i].Y * t0.X, V2.Dot(d[i], t0));  // Tangente gegen Sehne
                double a1 = Math.Atan2(t1.X * d[i].Y - t1.Y * d[i].X, V2.Dot(d[i], t1));
                if (Math.Abs(a0) > 0.6 || Math.Abs(a1) > 0.6) continue;              // unplausibel: gerade lassen
                double theta = Math.Abs(a0 + a1);
                if (theta < 1e-4) continue;
                int m = Math.Min((int)Math.Ceiling(theta / step), (int)(L[i] / minSeg));
                if (m < 2) continue;
                // Henkellänge eines Kreisbogens: 4/3·tan(θ/4)·R mit R = Sehne / (2·sin(θ/2))
                double k = L[i] * (4.0 / 3.0) * Math.Tan(theta / 4) / (2 * Math.Sin(theta / 2));
                if (Math.Sign(a0) != Math.Sign(a1)) k = L[i] / 3;                     // Wendepunkt
                V2 P1 = P0 + t0 * k, P2 = P3 - t1 * k;
                for (int q = 1; q < m; q++)
                {
                    double t = (double)q / m, u = 1 - t;
                    o2.Add(P0 * (u * u * u) + P1 * (3 * u * u * t) + P2 * (3 * u * t * t) + P3 * (t * t * t));
                }
            }
            return o2;
        }

        /// <summary>Versatz für CCW-Polygon: d &gt; 0 nach innen, d &lt; 0 nach außen</summary>
        public static List<V2> Offset(List<V2> p, double d)
        {
            int n = p.Count; var o = new List<V2>(n);
            for (int i = 0; i < n; i++)
            {
                V2 a = p[(i - 1 + n) % n], c = p[i], b = p[(i + 1) % n];
                V2 n1 = (c - a).LeftNormal(), n2 = (b - c).LeftNormal();
                V2 bis = n1 + n2; double bl = bis.Len;
                bis = bl < 1e-9 ? n1 : bis * (1 / bl);
                double cs = Math.Max(0.35, V2.Dot(bis, n1));
                o.Add(c + bis * (d / cs));
            }
            return o;
        }

        /// <summary>Versatz nach außen um r mit runden Außenecken (Kreisbogen um jede konvexe Ecke),
        /// Innenecken bekommen eine Gehrung. Für CCW-Polygone.</summary>
        public static List<V2> OffsetOutRound(List<V2> p, double r, double stepDeg = 10)
        {
            // fast doppelte Punkte vorab zusammenfassen – auch über den Anfang hinweg (sonst entsteht an einer
            // Ecke, die zugleich Start der Kontur ist, der Eckbogen zweimal übereinander)
            var pf = new List<V2>(p.Count);
            foreach (var v in p) if (pf.Count == 0 || V2.Dist(pf[pf.Count - 1], v) >= 0.2) pf.Add(v);
            while (pf.Count > 3 && V2.Dist(pf[pf.Count - 1], pf[0]) < 0.2) pf.RemoveAt(pf.Count - 1);
            if (pf.Count >= 3) p = pf;
            int n = p.Count; var o = new List<V2>(n * 2);
            double step = Math.Max(0.5, stepDeg) * Math.PI / 180;
            Action<V2> add = q => { if (o.Count == 0 || V2.Dist(o[o.Count - 1], q) > 0.01) o.Add(q); };
            for (int i = 0; i < n; i++)
            {
                // Nachbarn mit Mindestabstand: fast doppelte Punkte (z. B. an Ecken aus dem STL) ergeben sonst
                // zufällige Richtungen und Schlaufen im Versatz
                V2 c = p[i], a = c, b = c;
                for (int k = 1; k < n; k++) { a = p[(i - k + n) % n]; if (V2.Dist(a, c) >= 0.2) break; }
                for (int k = 1; k < n; k++) { b = p[(i + k) % n]; if (V2.Dist(b, c) >= 0.2) break; }
                // Punkt, der nur wenig von seinem Vorgänger entfernt ist, überspringen (Ecke wird am Nachbarn gebildet)
                if (V2.Dist(p[(i - 1 + n) % n], c) < 0.2 && i > 0) continue;
                V2 d1 = c - a, d2 = b - c;
                if (d1.Len < 1e-9 || d2.Len < 1e-9) continue;
                V2 n1 = d1.LeftNormal() * -1, n2 = d2.LeftNormal() * -1;   // Normalen nach außen
                double cross = d1.X * d2.Y - d1.Y * d2.X;
                if (cross >= 0)
                {
                    // Außenecke: Bogen von n1 nach n2 um den Eckpunkt
                    double a1 = Math.Atan2(n1.Y, n1.X), da = Math.Atan2(n2.Y, n2.X) - a1;
                    while (da < 0) da += 2 * Math.PI;
                    if (da > Math.PI) da -= 2 * Math.PI;
                    int steps = Math.Max(1, (int)Math.Ceiling(Math.Abs(da) / step));
                    for (int k = 0; k <= steps; k++)
                    {
                        double an = a1 + da * k / steps;
                        add(c + new V2(Math.Cos(an), Math.Sin(an)) * r);
                    }
                }
                else
                {
                    V2 bis = n1 + n2; double bl = bis.Len;
                    bis = bl < 1e-9 ? n1 : bis * (1 / bl);
                    double cs = Math.Max(0.35, V2.Dot(bis, n1));
                    add(c + bis * (r / cs));
                }
            }
            if (o.Count > 2 && V2.Dist(o[0], o[o.Count - 1]) < 0.01) o.RemoveAt(o.Count - 1);
            return o;
        }

        /// <summary>Schnittpunkt zweier Strecken (ohne gemeinsame Endpunkte)</summary>
        static bool SegIntersect(V2 a, V2 b, V2 c, V2 d, out V2 x)
        {
            x = new V2();
            V2 r = b - a, q = d - c; double den = r.X * q.Y - r.Y * q.X;
            if (Math.Abs(den) < 1e-12) return false;
            V2 ac = c - a;
            double t = (ac.X * q.Y - ac.Y * q.X) / den, u = (ac.X * r.Y - ac.Y * r.X) / den;
            if (t <= 1e-9 || t >= 1 - 1e-9 || u <= 1e-9 || u >= 1 - 1e-9) return false;
            x = a + r * t; return true;
        }

        /// <summary>Versatzlinie bereinigen: Punkte, die näher als r an der Ausgangskontur liegen, gehören zu den
        /// "Schwänzen" an spitzen Innenecken (Kerben) und werden entfernt; danach verbleibende Kreuzungen abschneiden.</summary>
        static List<V2> CleanOffset(List<V2> off, List<V2> contour, double r)
        {
            var o = new List<V2>(off.Count);
            // Toleranz: Eckbögen sitzen auf Konturpunkten, die bis zu 0,2 mm neben der echten Ecke liegen können
            double lim = Math.Min(r * 0.98 - 0.01, r - 0.25);
            foreach (var p in off) if (DistToLoop(contour, p) >= lim) o.Add(p);
            return o.Count >= 3 ? RemoveLoops(o) : RemoveLoops(off);
        }

        /// <summary>Selbstüberschneidungen eines geschlossenen Linienzugs entfernen: An jeder Kreuzung wird die
        /// kleinere Schleife (z. B. der "Schwalbenschwanz" eines Versatzes an einer spitzen Innenecke) abgeschnitten.</summary>
        static List<V2> RemoveLoops(List<V2> p)
        {
            for (int guard = 0; guard < 200 && p.Count > 3; guard++)
            {
                int n = p.Count; bool cut = false;
                // Begrenzungsrahmen je Kante für schnelles Aussortieren
                for (int i = 0; i < n && !cut; i++)
                {
                    V2 a = p[i], b = p[(i + 1) % n];
                    double x0 = Math.Min(a.X, b.X), x1 = Math.Max(a.X, b.X), y0 = Math.Min(a.Y, b.Y), y1 = Math.Max(a.Y, b.Y);
                    for (int j = i + 2; j < n; j++)
                    {
                        if (i == 0 && j == n - 1) continue;          // über den Anfang benachbart
                        V2 c = p[j], d = p[(j + 1) % n];
                        if (Math.Max(c.X, d.X) < x0 || Math.Min(c.X, d.X) > x1 || Math.Max(c.Y, d.Y) < y0 || Math.Min(c.Y, d.Y) > y1) continue;
                        V2 xp; if (!SegIntersect(a, b, c, d, out xp)) continue;
                        var inner = new List<V2> { xp }; for (int k = i + 1; k <= j; k++) inner.Add(p[k]);
                        var outer = new List<V2> { xp }; for (int k = j + 1; k < n; k++) outer.Add(p[k]); for (int k = 0; k <= i; k++) outer.Add(p[k]);
                        p = Math.Abs(Area(inner)) > Math.Abs(Area(outer)) ? inner : outer;
                        cut = true; break;
                    }
                }
                if (!cut) break;
            }
            return p;
        }

        static List<V2> RotateToNearest(List<V2> p, V2 anchor)
        {
            int bi = 0; double bd = double.MaxValue;
            for (int i = 0; i < p.Count; i++) { double dd = V2.Dist(p[i], anchor); if (dd < bd) { bd = dd; bi = i; } }
            var o = new List<V2>(p.Count);
            for (int i = 0; i < p.Count; i++) o.Add(p[(bi + i) % p.Count]);
            return o;
        }

        static bool Inside(List<V2> poly, V2 p)
        {
            bool c = false;
            for (int i = 0, j = poly.Count - 1; i < poly.Count; j = i++)
            {
                if (((poly[i].Y > p.Y) != (poly[j].Y > p.Y)) &&
                    (p.X < (poly[j].X - poly[i].X) * (p.Y - poly[i].Y) / (poly[j].Y - poly[i].Y) + poly[i].X)) c = !c;
            }
            return c;
        }

        /// <summary>Normale (Einheitsvektor, Vorzeichen beliebig) der Kante des Linienzugs, die p am nächsten liegt.</summary>
        static V2 LoopNormalAt(List<V2> poly, V2 p)
        {
            double best = double.MaxValue; V2 nrm = new V2(1, 0);
            for (int i = 0; i < poly.Count; i++)
            {
                V2 a = poly[i], b = poly[(i + 1) % poly.Count];
                double d = PointLineDist(p, a, b);
                if (d < best && V2.Dist(a, b) > 1e-9) { best = d; nrm = (b - a).LeftNormal(); }
            }
            return nrm;
        }

        static double DistToLoop(List<V2> poly, V2 p)
        {
            double m = double.MaxValue;
            for (int i = 0; i < poly.Count; i++) m = Math.Min(m, PointLineDist(p, poly[i], poly[(i + 1) % poly.Count]));
            return m;
        }

        /// <summary>Liegt p im Material? (gerade/ungerade über Außenkontur und alle Löcher)</summary>
        static bool InsideR(List<List<V2>> region, V2 p)
        {
            bool c = false;
            foreach (var lp in region) if (Inside(lp, p)) c = !c;
            return c;
        }

        static double DistR(List<List<V2>> region, V2 p)
        {
            double m = double.MaxValue;
            foreach (var lp in region) m = Math.Min(m, DistToLoop(lp, p));
            return m;
        }

        /// <summary>Strahl o + d·t: kleinstes t &gt; tMin, an dem eine Kontur der Region getroffen wird.</summary>
        static double RayHit(List<List<V2>> region, V2 o, V2 d, double tMin, out int loopIdx)
        {
            double best = double.MaxValue; loopIdx = -1;
            for (int li = 0; li < region.Count; li++)
            {
                var p = region[li];
                for (int i = 0; i < p.Count; i++)
                {
                    V2 a = p[i], b = p[(i + 1) % p.Count], e = b - a;
                    double den = d.X * e.Y - d.Y * e.X;
                    if (Math.Abs(den) < 1e-12) continue;
                    V2 ao = a - o;
                    double t = (ao.X * e.Y - ao.Y * e.X) / den;
                    double u = (ao.X * d.Y - ao.Y * d.X) / den;
                    if (u < 0 || u > 1 || t <= tMin) continue;
                    if (t < best) { best = t; loopIdx = li; }
                }
            }
            return best;
        }

        /// <summary>Bogenlänge des Punkts auf dem geschlossenen Linienzug, der p am nächsten liegt.</summary>
        static double ProjectArc(List<V2> c, double[] S, V2 p)
        {
            int n = c.Count; double best = double.MaxValue, bs = 0;
            for (int i = 0; i < n; i++)
            {
                V2 a = c[i], b = c[(i + 1) % n], ab = b - a; double l2 = V2.Dot(ab, ab);
                double t = l2 < 1e-18 ? 0 : Math.Max(0, Math.Min(1, V2.Dot(p - a, ab) / l2));
                double d = V2.Dist(p, a + ab * t);
                if (d < best) { best = d; bs = S[i] + t * (S[i + 1] - S[i]); }
            }
            return bs;
        }

        static double[] ArcLengths(List<V2> c)
        {
            int n = c.Count; var S = new double[n + 1];
            for (int i = 0; i < n; i++) S[i + 1] = S[i] + V2.Dist(c[i], c[(i + 1) % n]);
            return S;
        }

        /// <summary>Linienzug so drehen, dass er genau bei Bogenlänge s0 beginnt (Punkt wird eingefügt).</summary>
        static List<V2> RotateAtArc(List<V2> c, double[] S, double s0)
        {
            int n = c.Count; double P = S[n];
            s0 = Mod(s0, P);
            V2 p0, nn; PointAt(c, S, s0, out p0, out nn);
            var o = new List<V2> { p0 };
            int first = 0; while (first < n && S[first] <= s0 + 1e-9) first++;
            for (int k = 0; k < n; k++)
            {
                var q = c[(first + k) % n];
                if (V2.Dist(q, o[o.Count - 1]) > 0.005 && V2.Dist(q, p0) > 0.005) o.Add(q);
            }
            return o;
        }

        class Bridge { public double Sa, Sb; public V2 A, B; public Stroke Inner; public byte Kind = 1; }   // Kind 4 = Opferbrücke

        /// <summary>Weiteres Teil der Schicht (z. B. zweiter Turm): Opferbrücke von der Hauptwand hinüber, einmal um das
        /// Teil herum (mit eigenen Kreuzrippen) und daneben zurück – als Abstecher im durchgehenden Spiralpfad.</summary>
        class IslandLink
        {
            public Bridge Br; public V2 Foot1, Foot2; public int Placed;   // Füße der Brückenlinie an Hauptwand und Teil
            public List<RibMem> Mem = new List<RibMem>();
            public Stroke FlatWall, FlatBridge;   // für flache Schichten (Boden/Deckel)
        }

        /// <summary>Opferbrücke vorausschauend planen: Die Brücke ist eine Wand aus zwei Zügen und soll eine ebene, senkrechte
        /// Wand werden – also über viele Schichten auf derselben geraden Linie liegen. Die kürzeste Verbindung geht fast
        /// immer von einer Ecke aus; wandert die Ecke mit der Höhe, drehte sich die Brücke Schicht für Schicht wie ein
        /// Fächer. Deshalb werden Linien um die kürzeste Verbindung herum (± 24° in 3°-Schritten, ± 3 mm quer in 0,1 mm)
        /// durchprobiert und die genommen, die in den folgenden Schichten am längsten passt (beide Züge treffen
        /// Hauptwand und Teil sauber durch den Spalt); bei gleicher Dauer die nächste an der kürzesten Verbindung.
        /// Rückgabe {Punkt, Richtung} oder null.</summary>
        /// <param name="symAxis">Bei gleich guten Linien entscheidet die Lage quer zu dieser Achse (bleibt beim Spiegeln an einer
        /// Ebene senkrecht dazu gleich) – so bekommen spiegelbildliche Teile spiegelbildliche Brücken.</param>
        static V2[] PlanBridgeLine(int k0, V2 ic0, V2 s1, V2 s2, Func<V2, V2, bool> okNow,
                                   List<List<List<V2>>> regions, List<List<List<V2>>> extras, double w, double margin, V2 symAxis)
        {
            V2 d0 = (s2 - s1).Norm(), m0 = (s1 + s2) * 0.5;
            var cands = new List<V2[]>(); var cost = new List<double>();
            for (int ai = -8; ai <= 8; ai++)
            {
                double ra = ai * 3.0 * Math.PI / 180;
                V2 d = new V2(d0.X * Math.Cos(ra) - d0.Y * Math.Sin(ra), d0.X * Math.Sin(ra) + d0.Y * Math.Cos(ra)), nr = d.LeftNormal();
                for (int oi = -30; oi <= 30; oi++) { cands.Add(new[] { m0 + nr * (oi * 0.1), d }); cost.Add(Math.Abs(ai) * 0.3 + Math.Abs(oi) * 0.1); }
            }
            var alive = new List<int>();
            for (int c = 0; c < cands.Count; c++) if (okNow(cands[c][0], cands[c][1])) alive.Add(c);
            if (alive.Count == 0) return null;
            V2 icc = ic0;
            for (int kk = k0 + 1; kk < regions.Count && kk < k0 + 150; kk++)
            {
                // dasselbe Teil in der nächsten Schicht (nächster Schwerpunkt)
                int ii = -1; double bdd = 20; V2 cNext = icc;
                for (int i = 0; i < extras[kk].Count; i++)
                {
                    V2 ce = AreaCentroid(extras[kk][i]); double dd = V2.Dist(ce, icc);
                    if (dd < bdd) { bdd = dd; ii = i; cNext = ce; }
                }
                if (ii < 0) break;
                var mw = Offset(regions[kk][0], w / 2); var iw = Offset(extras[kk][ii], w / 2);
                if (mw.Count < 3 || iw.Count < 3 || Area(iw) <= 0) break;
                var Sm = ArcLengths(mw); var Si = ArcLengths(iw);
                var next = new List<int>();
                foreach (int c in alive) if (BridgeLineOk(mw, Sm, iw, Si, cands[c][0], cands[c][1], margin, 40)) next.Add(c);
                if (next.Count == 0) break;   // die bisher Übrigen halten am längsten
                alive = next; icc = cNext;
            }
            V2 sv = symAxis.LeftNormal();
            Func<int, double> key2 = c => V2.Dot(cands[c][1], sv) * 1000 + V2.Dot(cands[c][0], sv);
            int pick = alive[0];
            foreach (int c in alive)
                if (cost[c] < cost[pick] - 1e-9 || (Math.Abs(cost[c] - cost[pick]) <= 1e-9 && key2(c) < key2(pick) - 1e-9)) pick = c;
            return cands[pick];
        }

        /// <summary>Kürzeste Verbindung zwischen Hauptwand (cl) und Teil (icl), nie am Spiralstart (dort springt die Höhe der
        /// Wand um eine Schicht); bei ähnlicher Länge die Lage nahe prevMid bevorzugen</summary>
        static bool ShortestLink(List<V2> cl, double[] S, List<V2> icl, double seamGap, V2? prevMid, out V2 P1, out V2 P2)
        {
            double P = S[cl.Count];
            V2 b1 = cl[0], b2 = icl[0]; double best = double.MaxValue;
            Action<V2, V2> consider = (a, b) =>
            {
                double sc = V2.Dist(a, b) + (prevMid.HasValue ? 0.5 * V2.Dist((a + b) * 0.5, prevMid.Value) : 0);
                if (sc >= best) return;
                double sp = ProjectArc(cl, S, a);
                if (sp < seamGap || sp > P - seamGap) return;
                best = sc; b1 = a; b2 = b;
            };
            foreach (var q in icl) consider(ClosestOn(cl, q), q);
            foreach (var q in cl) consider(q, ClosestOn(icl, q));
            P1 = b1; P2 = b2;
            return best < double.MaxValue && V2.Dist(P1, P2) >= 1e-3;
        }

        /// <summary>Passt die Brückenlinie (Punkt M, Richtung d von der Hauptwand zum Teil)? Beide Züge (± margin quer zur
        /// Linie) müssen durch den Spalt von der Hauptwand direkt zum Teil führen, nicht länger als maxLen, und beide
        /// Wände nicht schleifend treffen.</summary>
        static bool BridgeLineOk(List<V2> cl, double[] S, List<V2> icl, double[] Si, V2 M, V2 d, double margin, double maxLen)
        {
            V2 n = d.LeftNormal(), q1, q2;
            if (!GapOnLine(cl, icl, M, d, out q1, out q2) || V2.Dist(q1, q2) > maxLen) return false;
            if (!WallAngleOk(cl, S, q1, d) || !WallAngleOk(icl, Si, q2, d)) return false;
            foreach (double o in new[] { -margin, margin })
            {
                V2 r1, r2;
                if (!GapOnLine(cl, icl, M + n * o, d, out r1, out r2) || V2.Dist(r1, r2) > maxLen) return false;
                if (Math.Abs(V2.Dot(r1 - q1, d)) > 2 || Math.Abs(V2.Dot(r2 - q2, d)) > 2) return false;   // derselbe Spalt
            }
            return true;
        }

        /// <param name="lineM">Brückenlinie (Punkt und Richtung von der Hauptwand zum Teil), vorausschauend geplant; ohne
        /// oder wenn sie nicht passt: kürzeste Verbindung</param>
        /// <param name="last">oberste Schicht des Teils: danach eine flache Auslaufrunde (Fluss von voll auf 0), keine Stufe</param>
        static IslandLink MakeIslandLink(List<V2> cl, List<V2> isRaw, double z, Settings s, V2? lineM, V2? lineD, List<RibMem> prevMem, bool spiral,
                                         bool last = false)
        {
            double w = s.RibW, hw = w / 2;
            var icl = Offset(isRaw, s.LineW / 2);
            if (icl.Count < 3 || Area(icl) <= 0) return null;
            var S = ArcLengths(cl); double P = S[cl.Count];
            double seamGap = hw + Math.Max(0.3, w);
            V2 P1 = cl[0], P2 = icl[0];
            bool onLine = lineM.HasValue && lineD.HasValue && GapOnLine(cl, icl, lineM.Value, lineD.Value, out P1, out P2);
            if (onLine) { double sp = ProjectArc(cl, S, P1); onLine = sp >= seamGap && sp <= P - seamGap; }
            if (!onLine && !ShortestLink(cl, S, icl, seamGap, lineM, out P1, out P2)) return null;
            if (V2.Dist(P1, P2) < 1e-3) return null;
            V2 d = (P2 - P1).Norm();
            V2 n = d.LeftNormal();
            // Füße beider Züge: die zur Brückenlinie parallelen Linien (± halber Abstand) mit den Wänden schneiden – so
            // laufen die Züge genau parallel und liegen auf den Zügen darunter
            Func<List<V2>, V2, V2> hitNear = (loop, o) =>
            {
                var hh = LineHits(new List<List<V2>> { loop }, o, d);
                if (hh.Count == 0) return ClosestOn(loop, o);
                double bt = hh[0].Key; foreach (var kv in hh) if (Math.Abs(kv.Key) < Math.Abs(bt)) bt = kv.Key;
                return Math.Abs(bt) < 2 * w + 0.5 ? o + d * bt : ClosestOn(loop, o);
            };
            double sPl = ProjectArc(cl, S, hitNear(cl, P1 + n * hw)), sMi = ProjectArc(cl, S, hitNear(cl, P1 - n * hw));
            if (Math.Abs(sPl - sMi) > P / 2 || Math.Abs(sPl - sMi) < 1e-6) return null;   // läge über dem Spiralstart
            int sideA = sPl < sMi ? 1 : -1;
            double sa = Math.Min(sPl, sMi), sb = Math.Max(sPl, sMi);
            V2 A, B, nn; PointAt(cl, S, sa, out A, out nn); PointAt(cl, S, sb, out B, out nn);
            // Teil gegen den Uhrzeigersinn umrunden (Material links): Start auf der Seite von A, den langen Weg bis zur anderen
            var Si = ArcLengths(icl); double Pi = Si[icl.Count];
            double sqP = ProjectArc(icl, Si, hitNear(icl, P2 + n * hw)), sqM = ProjectArc(icl, Si, hitNear(icl, P2 - n * hw));
            double sStart = sideA > 0 ? sqP : sqM, sEnd = sideA > 0 ? sqM : sqP;
            double longWay = Mod(sEnd - sStart, Pi);
            // An einer spitzen Stelle des Teils landen beide Füße auf derselben Seite der Spitze, vertauscht: dann
            // die beiden Enden tauschen (Umlaufrichtung bleibt; die Züge liegen ohnehin nur Bruchteile eines mm auseinander).
            // Früher fiel das Teil in dieser Schicht ganz aus.
            if (longWay < Pi / 2) { double t = sStart; sStart = sEnd; sEnd = t; longWay = Pi - longWay; }
            if (longWay < Pi / 2) return null;   // Seiten passen nicht zusammen (ungewöhnliche Form)
            var rot = RotateAtArc(icl, Si, sStart);
            double endTrim = Pi - longWay;
            V2 Qs = rot[0], Qe; PointAt(icl, Si, sEnd, out Qe, out nn);
            var lk = new IslandLink { Foot1 = P1, Foot2 = P2 };
            // flache Schichten: Wand des Teils und die Brücke als eigene Züge
            lk.FlatWall = ClosedStroke(icl, 0);
            lk.FlatBridge = new Stroke();
            lk.FlatBridge.Pts.Add(new PP(A, 4)); lk.FlatBridge.Pts.Add(new PP(Qs, 4)); lk.FlatBridge.Pts.Add(new PP(Qe, 4)); lk.FlatBridge.Pts.Add(new PP(B, 4));
            // Spirale: eigene Kreuzrippen an der Wand des Teils (wie eine Außenwand), Überhang wie üblich begrenzt
            var ribs = new List<Rib>();
            if (spiral && s.RibDepth >= s.LineW / 2 + w)
            {
                var region = new List<List<V2>> { isRaw };
                // Bezugspunkt des Rippenmusters: auf der von der Hauptwand abgewandten Seite des Teils, und das Muster
                // (A bei k·T + Wanderung, B bei (k+½)·T − Wanderung) um eine Viertel-Teilung verschoben, sodass es genau
                // um diesen Punkt spiegelsymmetrisch ist. So bekommen spiegelbildliche Teile (Canopy: Seitenteile links
                // und rechts) auch spiegelbildliche Rippen (vorher lag der Bezugspunkt bei allen Teilen in +x-Richtung).
                V2 ac = AreaCentroid(icl), mc = AreaCentroid(cl);
                V2 dOut = V2.Dist(ac, mc) > 1e-6 ? (ac - mc).Norm() : new V2(1, 0), refI = ac + dOut * 1000; int lhr;
                double tr = RayHit(new List<List<V2>> { icl }, ac, dOut, 0, out lhr);
                if (lhr >= 0) refI = ac + dOut * tr;
                int nfI = Math.Max(2, (int)Math.Round(Pi / Math.Max(1, s.RibSpacing)));
                double Ti = Pi / nfI, shI = z * Math.Tan(s.RibAngle * Math.PI / 180);
                ribs = PlanRibs(rot, region, z, nfI, s, false, endTrim, null, refI, phase: (shI - Ti / 4) / Pi, phaseB: (shI + Ti / 4) / Pi);
                double maxGrow = s.LayerH * Math.Tan(Math.Min(89, Math.Max(0, s.MaxOverhang)) * Math.PI / 180) + 0.01;
                double search = 1.5 * w + s.LayerH * Math.Tan(s.RibAngle * Math.PI / 180) + 0.05;
                LimitGrowth(ribs, prevMem, maxGrow, search, s.LineW / 2 + maxGrow, Math.Max(1.0, s.NearGap + 1));
                ribs.RemoveAll(rb => rb.D <= 0 || rb.Br != null);
                foreach (var rb in ribs) lk.Mem.Add(new RibMem { M = rb.M, N = rb.N, D = rb.D });
            }
            int placed;
            var inner = EmitRibs(rot, ribs, null, endTrim, s, out placed);
            lk.Placed = placed;
            lk.Br = new Bridge { Sa = sa, Sb = sb, A = A, B = B, Inner = inner, Kind = 4 };
            if (spiral && last) AppendFade(inner);
            // die Brücke selbst trägt die nächste Schicht der Brücke (wie eine Rippe)
            lk.Mem.Add(new RibMem { M = A, N = (Qs - A).Norm(), D = V2.Dist(A, Qs) });
            lk.Mem.Add(new RibMem { M = B, N = (Qe - B).Norm(), D = V2.Dist(B, Qe) });
            return lk;
        }

        /// <summary>Auslaufrunde: Die Spirale steigt über ihre Runde um eine Schicht an; oben bliebe deshalb eine Stufe
        /// (vor dem Deckel bzw. an der offenen Oberkante). Dieselbe Runde wird danach noch einmal flach auf der Endhöhe
        /// abgefahren, der Fluss jeweils nur so viel, wie an der Stelle noch bis zur Endhöhe fehlt (am Anfang voll, am
        /// Ende 0). Abstecher (Löcher, weitere Teile) behalten ihre eigene Rampe und werden ausgelassen.</summary>
        static void AppendFade(Stroke st)
        {
            var src = new List<PP>(st.Pts);
            if (src.Count < 2) return;
            var up = src[src.Count - 1]; up.F = 1; up.Thin = 1; up.Kind = 0; up.Det = false; up.Fade = true; st.Pts.Add(up);   // auf die Endhöhe (ohne Material)
            var go = src[0]; go.F = 1; go.Thin = 1; go.Kind = 0; go.Det = false; go.Fade = true; st.Pts.Add(go);                // zum Anfang der Runde (ohne Material)
            bool skipped = false;
            foreach (var p in src)
            {
                if (p.Det) { skipped = true; continue; }
                var q = p; q.Thin = Math.Max(0, Math.Min(1, p.F)); q.F = 1; q.Fade = true;
                if (skipped) { q.Kind = 0; skipped = false; }   // statt Abstecher direkt an der Wand weiter
                st.Pts.Add(q);
            }
        }

        /// <summary>Oberste Spiralschicht: Auch Abstecher (Löcher, weitere Teile ohne eigene Auslaufrunde) laufen flach aus –
        /// direkt nach ihrer Runde, auf ihre eigene Endhöhe (ihre Rampe beginnt am Abzweig).</summary>
        static void InsertDetourFades(Stroke st)
        {
            var p = st.Pts; var o = new List<PP>(p.Count * 2);
            int i = 0;
            while (i < p.Count)
            {
                if (!p[i].Det) { o.Add(p[i]); i++; continue; }
                int a = i; bool hasFade = false;
                while (i < p.Count && p[i].Det) { if (p[i].Fade) hasFade = true; o.Add(p[i]); i++; }
                if (hasFade || i - a < 3) continue;
                double bse = p[a].F;   // Anfang der Rampe (Ankunft am Loch)
                var tmp = new Stroke();
                for (int k = a; k < i; k++) { var q = p[k]; q.F -= bse; q.Det = false; tmp.Pts.Add(q); }
                int n0 = tmp.Pts.Count;
                AppendFade(tmp);
                for (int k = n0; k < tmp.Pts.Count; k++) { var q = tmp.Pts[k]; q.F += bse; q.Det = true; o.Add(q); }
            }
            st.Pts.Clear(); st.Pts.AddRange(o);
        }

        /// <summary>Abstecher (Löcher, weitere Teile) haben eine eigene Rampe, deren Höhe am Abzweig von der Hauptwand hängt.
        /// Wechselt der Abzweig sprunghaft (andere Verbindungsrippe, Brücke an anderer Stelle, Teil gerade abgespalten),
        /// säße der ganze Abstecher bis zu zwei Schichten zu hoch oder zu tief – sichtbar als Lücke. Dann wird er um die
        /// typische Abweichung (Median) zu seiner Wand darunter verschoben. Die Verschiebung bleibt in den folgenden
        /// Schichten erhalten (mem: je Abstecher Mitte + Verschiebung); kleine, stetige Abweichungen (wandernder Anfang
        /// der Rampe) gleichen sich von selbst aus und werden bewusst nicht nachgeführt.</summary>
        static void AlignDetours(Stroke st, Func<V2, double> zBelow, double z0, double h, List<double[]> mem)
        {
            var next = new List<double[]>();
            var p = st.Pts;
            int i = 0;
            while (i < p.Count)
            {
                if (!p[i].Det) { i++; continue; }
                int a = i; while (i < p.Count && p[i].Det) i++;
                double cx = 0, cy = 0; int nc = 0;
                for (int k = a; k < i; k++) if (p[k].Kind == 0) { cx += p[k].X; cy += p[k].Y; nc++; }
                if (nc == 0) continue;
                var c = new V2(cx / nc, cy / nc);
                double d = 0, bd = 5; bool known = false;
                foreach (var m in mem) { double dm = V2.Dist(new V2(m[0], m[1]), c); if (dm < bd) { bd = dm; d = m[2]; known = true; } }
                bool fill = false;
                if (zBelow != null)
                {
                    var offs = new List<double>();
                    for (int k = a; k < i; k++)
                    {
                        if (p[k].Kind != 0 || p[k].Fade) continue;
                        double zb = zBelow(new V2(p[k].X, p[k].Y));
                        if (!double.IsNaN(zb)) offs.Add((zb - z0) / h + 1 - (p[k].F + d));
                    }
                    if (offs.Count >= 5)
                    {
                        offs.Sort();
                        double med = offs[offs.Count / 2];
                        if (Math.Abs(med) > 0.3) { d += med; fill = true; }
                        // neu (z. B. gerade abgespalten): Die Wand darunter stieg anders an (über einen anderen Umfang) –
                        // es bleibt ein flacher Keil, auch nach dem Angleichen
                        if (!known) fill = true;
                    }
                }
                if (d != 0) for (int k = a; k < i; k++) { var q = p[k]; q.F += d; p[k] = q; }
                if (fill)
                {
                    // In dieser einen Schicht den Fluss je Punkt an den echten Abstand zur Wand darunter anpassen (wie beim
                    // ersten Deckel): mehr Material, wo der Spalt größer ist, weniger, wo er kleiner ist
                    for (int k = a; k < i; k++)
                    {
                        if (p[k].Kind != 0 || p[k].Fade) continue;
                        double zb = zBelow(new V2(p[k].X, p[k].Y));
                        if (double.IsNaN(zb)) continue;
                        double t = (z0 + h * p[k].F - zb) / h;
                        var q = p[k]; q.Thin = 1 - Math.Max(0.4, Math.Min(1.8, t)); p[k] = q;
                    }
                }
                next.Add(new[] { c.X, c.Y, d });
            }
            mem.Clear(); mem.AddRange(next);
        }

        /// <summary>Höhe der Wand (Oberkante) einer Spiralschicht an einer Stelle: nächster Wandpunkt im Umkreis von
        /// 0,35 mm, sonst NaN</summary>
        static Func<V2, double> WallHeights(Layer L)
        {
            var grid = new Dictionary<long, List<double[]>>();
            Func<double, double, long> key = (x, y) => ((long)Math.Floor(x) << 32) ^ (long)(uint)(int)Math.Floor(y);
            foreach (var st in L.Strokes)
            {
                var p = st.Pts;
                for (int i = 1; i < p.Count; i++)
                {
                    if (p[i].Kind != 0 || p[i].Thin >= 1 || p[i - 1].Thin >= 1 || p[i].F < 0 || p[i - 1].F < 0) continue;   // Fahrt ohne Material nicht
                    double dx = p[i].X - p[i - 1].X, dy = p[i].Y - p[i - 1].Y, d = Math.Sqrt(dx * dx + dy * dy);
                    int n = Math.Max(1, (int)Math.Ceiling(d / 0.25));
                    for (int k = 0; k <= n; k++)
                    {
                        double t = (double)k / n, x = p[i - 1].X + dx * t, y = p[i - 1].Y + dy * t;
                        double zz = L.Z0 + (L.Z1 - L.Z0) * (p[i - 1].F + (p[i].F - p[i - 1].F) * t);
                        long kk = key(x, y); List<double[]> c;
                        if (!grid.TryGetValue(kk, out c)) grid[kk] = c = new List<double[]>();
                        c.Add(new[] { x, y, zz });
                    }
                }
            }
            return q =>
            {
                double bd = 0.35 * 0.35, bz = double.NaN;
                for (int ix = -1; ix <= 1; ix++)
                    for (int iy = -1; iy <= 1; iy++)
                    {
                        List<double[]> c;
                        if (!grid.TryGetValue(key(q.X + ix, q.Y + iy), out c)) continue;
                        foreach (var u in c) { double d2 = (u[0] - q.X) * (u[0] - q.X) + (u[1] - q.Y) * (u[1] - q.Y); if (d2 < bd) { bd = d2; bz = u[2]; } }
                    }
                return bz;
            };
        }

        /// <summary>Brückenlinie (Punkt M, Richtung d von der Hauptwand zum Teil): Abschnitt, der von der Hauptwand (cl)
        /// direkt zum Teil (icl) durch den freien Spalt führt und M am nächsten liegt</summary>
        static bool GapOnLine(List<V2> cl, List<V2> icl, V2 M, V2 d, out V2 q1, out V2 q2)
        {
            q1 = q2 = M;
            var hh = LineHits(new List<List<V2>> { cl, icl }, M, d);
            double bestD = double.MaxValue; bool ok = false;
            for (int i = 0; i + 1 < hh.Count; i++)
            {
                if (hh[i].Value != 0 || hh[i + 1].Value != 1) continue;
                double t0 = hh[i].Key, t1 = hh[i + 1].Key;
                V2 mid = M + d * ((t0 + t1) / 2);
                if (Inside(cl, mid) || Inside(icl, mid)) continue;   // nicht durch den Spalt
                double dd = t0 > 0 ? t0 : (t1 < 0 ? -t1 : 0);
                if (dd < bestD) { bestD = dd; q1 = M + d * t0; q2 = M + d * t1; ok = true; }
            }
            return ok && bestD < 5;
        }

        /// <summary>Trifft die Linie (Richtung d) die Wand am Punkt q steil genug (nicht schleifend)?</summary>
        static bool WallAngleOk(List<V2> loop, double[] S, V2 q, V2 d)
        {
            V2 pw, nw; PointAt(loop, S, ProjectArc(loop, S, q), out pw, out nw);
            return Math.Abs(V2.Dot(nw, d)) >= 0.35;
        }

        /// <summary>Nächster Punkt auf dem geschlossenen Linienzug</summary>
        static V2 ClosestOn(List<V2> poly, V2 p)
        {
            double bd = double.MaxValue; V2 best = poly[0];
            for (int i = 0; i < poly.Count; i++)
            {
                V2 a = poly[i], b = poly[(i + 1) % poly.Count], ab = b - a; double l2 = V2.Dot(ab, ab);
                double t = l2 < 1e-18 ? 0 : Math.Max(0, Math.Min(1, V2.Dot(p - a, ab) / l2));
                V2 q = a + ab * t; double dd = V2.Dist(p, q);
                if (dd < bd) { bd = dd; best = q; }
            }
            return best;
        }

        /// <summary>Opferbrücken zu weiteren Teilen in den Pfad der Hauptwand aufnehmen; Rippen an diesen Stellen entfallen</summary>
        static void AddIslandBridges(List<Rib> plain, List<Bridge> bridges, List<Bridge> extra, double w)
        {
            if (extra == null) return;
            foreach (var br in extra)
            {
                // liegt dort schon ein Abstecher (Lochverbindung), hat der Vorrang
                if (bridges.Exists(o => o.Sb > br.Sa - 2 * w && o.Sa < br.Sb + 2 * w)) continue;
                plain.RemoveAll(rb => rb.Sb > br.Sa - 2 * w && rb.Sa < br.Sb + 2 * w);
                bridges.Add(br);
            }
        }

        /// <summary>Rippe der vorherigen Schicht (für die Überhang-Begrenzung)</summary>
        public class RibMem { public V2 M, N; public double D; }

        /// <summary>Rippen dürfen je Schicht höchstens um maxGrow länger werden als die stützende Rippe
        /// darunter (45° Überhang = eine Schichthöhe). Ohne Stütze beginnen sie mit Mindestlänge.</summary>
        static void LimitGrowth(List<Rib> ribs, List<RibMem> prev, double maxGrow, double search, double startD, double maxBridge)
        {
            if (prev == null) return; // Schicht liegt auf der Druckplatte bzw. einem geschlossenen Boden
            foreach (var rb in ribs)
            {
                if (rb.D <= 0 || rb.Br != null || rb.Shell) continue;
                // Rippen in Ecken dürfen immer den ganzen freien Platz bis zur Winkelhalbierenden nutzen
                if (rb.CornerLimited) continue;
                // Rippen der Schicht darunter, die nah genug an dieser Rippe liegen
                V2 tipR = rb.M + rb.N * rb.D;
                var near = new List<RibMem>();
                foreach (var pm in prev)
                    if (SegDist(rb.M, tipR, pm.M, pm.M + pm.N * pm.D) <= search) near.Add(pm);
                // Entlang der Rippe von der Wand aus prüfen, wie weit darunter durchgehend Material liegt
                // (Wand, eigene Rippe darunter oder Gegenrippe von der anderen Wand – auch gedreht/versetzt)
                // Kurze Brücke: Liegt nach einer Lücke von höchstens maxBridge wieder Material darunter (z. B. die
                // Spitze der Gegenrippe von der anderen Wand), wird die Lücke wie beim Brückendruck überspannt.
                double supported = startD - maxGrow, gapStart = -1;
                for (double t = startD - maxGrow; t <= rb.D + 1e-9; t += 0.1)
                {
                    V2 p = rb.M + rb.N * t;
                    bool ok = false;
                    foreach (var pm in near)
                    {
                        // nur was wirklich über der Rippe darunter liegt (nicht hinter ihrer Spitze)
                        V2 rel = p - pm.M;
                        double along = V2.Dot(rel, pm.N);
                        if (along < -0.3 || along > pm.D + 0.02) continue;
                        if (Math.Abs(rel.X * pm.N.Y - rel.Y * pm.N.X) <= search) { ok = true; break; }
                    }
                    if (ok) { gapStart = -1; supported = t; continue; }
                    if (gapStart < 0) gapStart = t;
                    if (t - gapStart > maxBridge) break;
                }
                double allowed = Math.Max(startD, supported + maxGrow);
                if (Log != null && rb.D > allowed + 0.3)
                {
                    double bd = 99; RibMem bp = null;
                    foreach (var pm in prev) { double d0 = V2.Dist(pm.M, rb.M); if (d0 < bd) { bd = d0; bp = pm; } }
                    Log("z=" + LogZ.ToString("0.00") + " LIMIT M=" + rb.M.X.ToString("0.00") + "/" + rb.M.Y.ToString("0.00") + " D=" + rb.D.ToString("0.00") + " erlaubt=" + allowed.ToString("0.00") + " forced=" + rb.Forced + " welded=" + rb.Welded +
                        (bp != null ? " naechsteDarunter M=" + bp.M.X.ToString("0.00") + "/" + bp.M.Y.ToString("0.00") + " Abst=" + bd.ToString("0.00") + " D=" + bp.D.ToString("0.00") + " Winkel=" + (Math.Acos(Math.Max(-1, Math.Min(1, V2.Dot(bp.N, rb.N)))) * 180 / Math.PI).ToString("0") : ""));
                }
                if (rb.Kiss)
                {
                    // Paar noch nicht verbunden: ohne Treffpunkt-Wechsel jede Schicht weiterwachsen;
                    // die Gegenrippe (Rest bis zur Spitze) wächst von der anderen Wand entgegen
                    if (allowed < rb.KissLong - 1e-6) { rb.D = allowed; rb.Grown = true; }
                    continue;
                }
                if (rb.D > allowed + 1e-6) { rb.D = allowed; rb.Span = false; rb.Grown = true; }
            }
        }

        /// <summary>Flächenschwerpunkt eines Polygons (unabhängig davon, wie dicht die Punkte liegen)</summary>
        static V2 AreaCentroid(List<V2> p)
        {
            double a = 0, cx = 0, cy = 0;
            for (int i = 0, j = p.Count - 1; i < p.Count; j = i++)
            {
                double f = p[j].X * p[i].Y - p[i].X * p[j].Y;
                a += f; cx += (p[j].X + p[i].X) * f; cy += (p[j].Y + p[i].Y) * f;
            }
            return Math.Abs(a) < 1e-9 ? cen0(p) : new V2(cx / (3 * a), cy / (3 * a));
        }

        static V2 cen0(List<V2> p)
        {
            V2 c = new V2(0, 0); foreach (var q in p) c = c + q;
            return c * (1.0 / Math.Max(1, p.Count));
        }

        /// <summary>Spiralschicht: Außenwand mit Rippen; jedes Loch wird über einen Durchbruch
        /// (doppelwandiger Steg) angefahren, einmal umrundet und wieder verlassen.</summary>
        static Stroke SpiralLayer(List<V2> cl, List<List<V2>> holeCl, List<List<V2>> region, double z, int nf, Settings s,
                                  List<V2[]> bridgeMem, V2 refPt, double phase, double phaseB, List<RibMem> ribMem, List<V2> pairMem, bool limitGrowth, out int placed,
                                  List<Bridge> extra = null, ShellZone zone = null)
        {
            placed = 0; LogZ = z;
            // auf der Druckplatte / über geschlossenem Boden: Rippen sofort in voller Länge
            List<RibMem> prevMem = limitGrowth ? ribMem : null;
            double w = s.RibW;
            var S = ArcLengths(cl); double P = S[cl.Count];
            // Überhang: höchstens 45° -> je Schicht um eine Schichthöhe länger als die Rippe darunter
            double maxGrow = s.LayerH * Math.Tan(Math.Min(89, Math.Max(0, s.MaxOverhang)) * Math.PI / 180) + 0.01;
            // nur die Rippe direkt darunter zählt: seitliche Wanderung je Schicht + halbe Rippenbreite
            // seitliche Toleranz: Rippe darunter darf so weit daneben liegen (Wanderung je Schicht + halbe Breite)
            // Die Rippe darunter ist 2 Züge breit (Material ± w um ihre Mittellinie); dazu die Wanderung je
            // Schicht. So bleibt eine Rippe auch gestützt, wenn sie sich nach einer Kreuzung seitlich abspaltet.
            double search = 1.5 * w + s.LayerH * Math.Tan(s.RibAngle * Math.PI / 180) + 0.05;
            // neue Rippe ohne Stütze darunter: ragt höchstens eine Schichthöhe (45°) über die Wand hinaus
            double startD = s.LineW / 2 + maxGrow;
            // kürzeste Brücke, die zwischen zwei gestützten Stellen frei überspannt werden darf (wie Brückendruck)
            double maxBridge = Math.Max(1.0, s.NearGap + 1);
            var ribNew = new List<RibMem>();

            // 1) Rippen der Außenwand planen
            var pairNew = new List<V2>();   // Lagen der Rippen, die in dieser Schicht ein Paar bilden
            var outerRibs = PlanRibs(cl, region, z, nf, s, false, 0, null, refPt, null, pairMem, pairNew, false, phase, phaseB);
            var pairPrev = new List<V2>(pairMem);   // Paare der Schicht darunter (für die Beinahe-Treffer)
            pairMem.Clear(); pairMem.AddRange(pairNew);
            LimitGrowth(outerRibs, prevMem, maxGrow, search, startD, maxBridge);
            if (zone != null) MergeShellZone(outerRibs, zone, s);

            // 2) Je Loch wird eine dieser Rippen zur Verbindung: statt an der Spitze umzukehren läuft
            //    sie bis zur Lochwand durch, umrundet das Loch und kehrt in derselben Rippe zurück.
            //    Gewählt wird die Rippe, die der Verbindung der Schicht darunter am nächsten liegt ->
            //    die Verbindung folgt einer Rippe schräg nach oben und fällt im Muster nicht auf.
            var bridges = new List<Bridge>();
            var newMem = new List<V2[]>();
            for (int hi = 0; hi < holeCl.Count; hi++)
            {
                var hc = holeCl[hi];
                if (hc.Count < 3) continue;
                V2 cen = new V2(0, 0); foreach (var q in hc) cen = cen + q; cen = cen * (1.0 / hc.Count);
                V2 prevPt = new V2(); bool found = false; double bd = 10;
                foreach (var m in bridgeMem) { double d = V2.Dist(m[0], cen); if (d < bd) { bd = d; prevPt = m[1]; found = true; } }

                Rib conn = null; double bestScore = double.MaxValue;
                foreach (var orb in outerRibs)
                {
                    if (orb.Br != null || orb.Used || orb.Shell) continue;
                    // bevorzugt: Rippe zeigt auf dieses Loch und der Weg dorthin ist kurz;
                    // dazu Nähe zur Verbindung der Schicht darunter (folgt dann einer Rippe schräg nach oben)
                    bool hitsThis = orb.HitLoop == hi + 1;
                    double score = hitsThis ? orb.RayT : 1000 + DistToLoop(hc, orb.M);
                    if (found) score += 2 * V2.Dist(orb.M, prevPt);
                    // Die Verbindung muss wie jede Rippe senkrecht zu beiden Wänden laufen: Rippen in Ecken
                    // (durch die Winkelhalbierende begrenzt) oder solche, die schräg auf die Lochwand treffen
                    // (sie würden die Winkelhalbierende überqueren), nur als letzte Wahl.
                    if (orb.CornerLimited) score += 600;
                    else if (hitsThis && Math.Abs(V2.Dot(orb.N, LoopNormalAt(region[hi + 1], orb.Hit))) < Math.Cos(25 * Math.PI / 180)) score += 600;
                    if (score < bestScore) { bestScore = score; conn = orb; }
                }
                Rib connRib;
                if (conn != null) { connRib = conn; conn.Used = true; }
                else
                {
                    // keine Rippe vorhanden: Verbindung an der engsten Stelle wie eine Rippe anlegen
                    double best = double.MaxValue; V2 bp = cl[0];
                    foreach (var v in cl) { double d = DistToLoop(hc, v); if (d < best) { best = d; bp = v; } }
                    double sr = Mod(ProjectArc(cl, S, bp), P);
                    sr = Math.Max(w, Math.Min(P - w, sr));
                    V2 A0, B0, nn;
                    PointAt(cl, S, sr - w / 2, out A0, out nn);
                    PointAt(cl, S, sr + w / 2, out B0, out nn);
                    connRib = new Rib { Sa = sr - w / 2, Sb = sr + w / 2, A = A0, B = B0, M = (A0 + B0) * 0.5 };
                    outerRibs.Add(connRib);
                }
                newMem.Add(new[] { cen, connRib.M });
                bridges.Add(new Bridge { Sa = connRib.Sa, Sb = connRib.Sb, A = connRib.A, B = connRib.B });
                connRib.Br = bridges[bridges.Count - 1];
                connRib.ConnHole = hi;
            }
            var oldMem = new List<V2[]>(bridgeMem);   // enthält je Loch auch die Rippenzahl der Schicht darunter
            bridgeMem.Clear(); bridgeMem.AddRange(newMem);

            // 3) Je Loch: eigenes gleichmäßiges Rautenmuster der Lochwand + Gegenrippen, die sich mittig
            //    mit den Außenrippen in Reichweite verschweißen und dort die nächste Musterrippe ersetzen.
            //    Erst alle Löcher planen, dann die Löcher untereinander abgleichen (Stege von Loch zu Loch),
            //    erst danach den Pfad erzeugen.
            var jobs = new List<HoleJob>();
            foreach (var connRib in outerRibs)
            {
                if (connRib.Br == null) continue;
                int hi = connRib.ConnHole; var hc = holeCl[hi];
                // Landepunkt auf der Lochwand: in Verlängerung der Rippe
                int hl; V2 dir = connRib.N.Len > 0.5 ? connRib.N : (cen0(hc) - connRib.M).Norm();
                double th = RayHit(new List<List<V2>> { hc }, connRib.M, dir, 0.05, out hl);
                V2 Q = hl >= 0 ? connRib.M + dir * th : hc[0];
                // Hinweg landet bei hq + w/2, Loch wird im Uhrzeigersinn umrundet, Rückweg startet bei
                // hq - w/2 -> Hin- und Rückweg liegen wie die zwei Züge einer Rippe aneinander.
                var Sh = ArcLengths(hc);
                double hq = ProjectArc(hc, Sh, Q);
                var rot = RotateAtArc(hc, Sh, hq + w / 2);
                var Sr = ArcLengths(rot); double Pr = Sr[rot.Count];
                V2 hcen = cen0(hc);
                // Bezugspunkt des Lochmusters: vom Flächenschwerpunkt des Lochs waagerecht nach rechts bis zur Wand.
                // (Früher: nächster Punkt zu einem 1 m entfernten Punkt – das hängt an Rundungsstellen der Kontur und
                //  sprang dadurch gelegentlich um mehrere Zehntel, das ganze Muster mit.)
                V2 hRef = hcen + new V2(1000, 0);
                {
                    V2 ac = AreaCentroid(hc); int lhr;
                    double tr = RayHit(new List<List<V2>> { hc }, ac, new V2(1, 0), 0, out lhr);
                    if (lhr >= 0) hRef = ac + new V2(tr, 0);
                }
                // Rippenzahl je Richtung auf der Lochwand: aus dem Lochumfang, aber mit Gedächtnis – sie
                // ändert sich erst, wenn der Umfang deutlich (3/4 Rippenabstand) davon abweicht. So bleibt
                // das Muster von Schicht zu Schicht gleich und wandert nur stetig weiter.
                double rawN = Pr / Math.Max(1, s.RibSpacing);
                V2[] prevH = null;
                foreach (var m in oldMem) if (m.Length > 3 && V2.Dist(m[0], hcen) < 10) { prevH = m; break; }
                int nfh = Math.Max(2, (int)Math.Round(rawN));
                if (prevH != null && Math.Abs(rawN - prevH[2].X) < 0.75) nfh = Math.Max(2, (int)prevH[2].X);
                // Wanderung des Lochmusters wie außen als aufsummierter Anteil am Lochumfang (gleicher Winkel)
                double tanH = Math.Tan(s.RibAngle * Math.PI / 180);
                double phH = prevH != null ? prevH[3].X + s.LayerH * tanH / Math.Max(1e-6, Pr) : z * tanH / Math.Max(1e-6, Pr);
                for (int bi = 0; bi < bridgeMem.Count; bi++)
                    if (V2.Dist(bridgeMem[bi][0], hcen) < 1e-6) { bridgeMem[bi] = new[] { bridgeMem[bi][0], bridgeMem[bi][1], new V2(nfh, 0), new V2(phH, 0) }; break; }
                bool noInner = s.InnerRibs < 0.5;   // Lochwand ohne eigene Rippen: nur glatt umrunden
                // Eigenes Rautenmuster der Lochwand: fester Bezugspunkt in der Ebene (rechts vom Loch), wandert
                // je Schicht wie außen um Schichthöhe x tan(Rippenwinkel) -> gleichmäßig, ohne Sprünge.
                // Wo die Außenwand in Reichweite ist, entfällt die Musterrippe – dort kommen die Gegenrippen.
                // Liegt ein anderes Loch in Reichweite, wird ein Steg von Loch zu Loch gedruckt (auch ohne Innenrippen).
                var holeRibs = PlanRibs(rot, region, z, nfh, s, true, w, null, hRef, null, null, null, false, phH, phH,
                                        hi + 1, noInner);

                // Außenrippen, die die Verbindung kreuzen oder berühren, kürzen (vor den Gegenrippen)
                foreach (var orb in outerRibs)
                {
                    if (orb.Br != null || ReferenceEquals(orb, connRib) || orb.D <= 0) continue;
                    if (SegDist(orb.M, orb.Tip, connRib.M, Q) >= 1.3 * w) continue;
                    double lo = 0, hiD = orb.D;
                    for (int k = 0; k < 14; k++) { double mid = (lo + hiD) / 2; if (SegDist(orb.M, orb.M + orb.N * mid, connRib.M, Q) >= 1.3 * w) lo = mid; else hiD = mid; }
                    orb.D = lo >= s.LineW / 2 + w ? lo : 0;
                    orb.Kiss = false; orb.Span = false;
                }

                // Gegenrippen: liegen exakt auf der Linie der Außenrippe (Start dort, wo die Linie die
                // Lochwand trifft, Richtung genau zurück), Länge so, dass sich die Spitzen um 0,3 w überlappen.
                var hsL = new List<double>(); var dirL = new List<V2>(); var dL = new List<double>(); var halfL = new List<double>();
                var taken = new HashSet<Rib>();   // Musterrippen, die zur Gegenrippe geworden sind
                var loopOnly = new List<List<V2>> { rot };
                foreach (var orb in outerRibs)
                {
                    if (!orb.Kiss || orb.HitLoop != hi + 1 || orb.Br != null) continue;
                    int hl2; double tH = RayHit(loopOnly, orb.M, orb.N, 0.05, out hl2);
                    if (hl2 < 0) { orb.D = orb.Reach; orb.Kiss = false; continue; }
                    // Gegenrippe steht senkrecht auf der Lochwand: Fußpunkt = nächster Punkt der Lochwand
                    // zur Spitze der Außenrippe, sie läuft genau dorthin und verschweißt mit ihr.
                    V2 tip = orb.M + orb.N * orb.D;
                    double hs = ProjectArc(rot, Sr, tip);
                    V2 hp, hn; PointAt(rot, Sr, hs, out hp, out hn);
                    V2 toTip = (tip - hp).Norm();
                    double di = V2.Dist(hp, tip) + 0.15 * w;  // bis zur Spitze, leicht überlappend
                    double knick = -V2.Dot(toTip, orb.N);       // 1 = beide Hälften auf einer Linie
                    bool roomy = hs > 2 * w && hs < Pr - w - 2 * w;
                    if (!roomy || knick < 0.5 || di < s.LineW / 2 + 0.2)
                    {
                        // keine saubere Gegenrippe möglich (neben der Verbindung, Knick > 60° oder zu kurz):
                        // die Außenrippe überspannt den Abstand allein bis in die Lochwand
                        orb.D = tH; orb.Kiss = false; orb.Span = true; continue;
                    }
                    hsL.Add(hs); dirL.Add(hn); dL.Add(di); halfL.Add(w / 2);
                }
                // nach Lage sortieren; zu eng liegende Gegenrippen (Innenumfang ist kleiner) zu einer
                // Rippe in ihrer Mitte zusammenlegen, statt eine wegzulassen -> jede Außenrippe trifft.
                // Länge: bis zur Spitze der am weitesten hereinragenden Außenrippe, höchstens eine Zugbreite darüber
                // hinaus. Ist die andere Außenrippe kürzer (wächst gerade erst nach oder endet an einer Ecke), liefe
                // die Gegenrippe sonst seitlich versetzt an der langen Außenrippe entlang und überlagerte sie
                // (z. B. an der Kerbe zwischen zwei Löchern). Die kurze wächst bis zur Gegenrippe nach.
                var idx = new List<int>(); for (int k = 0; k < hsL.Count; k++) idx.Add(k);
                idx.Sort((x, y) => hsL[x].CompareTo(hsL[y]));
                var fc = new List<double>(); var fd = new List<double>(); var fdMin = new List<double>(); var fdir = new List<V2>(); var fh = new List<double>();
                foreach (int k in idx)
                {
                    int last = fc.Count - 1;
                    if (last >= 0 && hsL[k] - fc[last] < fh[last] + halfL[k] + w)
                    {
                        fc[last] = (fc[last] + hsL[k]) / 2;
                        fd[last] = Math.Max(fd[last], dL[k]);
                        fdMin[last] = Math.Min(fdMin[last], dL[k]);
                        fdir[last] = (fdir[last] + dirL[k]).Norm(); // beide senkrecht zur Lochwand -> Mittel ebenso
                        fh[last] = Math.Max(fh[last], halfL[k]);
                    }
                    else { fc.Add(hsL[k]); fd.Add(dL[k]); fdMin.Add(dL[k]); fdir.Add(dirL[k]); fh.Add(halfL[k]); }
                }
                var forced = new List<Rib>();
                for (int k = 0; k < fc.Count; k++)
                {
                    double hs = fc[k], hw = fh[k];
                    V2 A, B, nn;
                    PointAt(rot, Sr, hs - hw, out A, out nn);
                    PointAt(rot, Sr, hs + hw, out B, out nn);
                    forced.Add(new Rib { Sa = hs - hw, Sb = hs + hw, A = A, B = B, M = (A + B) * 0.5, N = fdir[k], D = Math.Min(fd[k], fdMin[k] + w), Forced = true });
                }
                // Übrige Musterrippen der Lochwand bleiben stehen. Sitzt eine Gegenrippe direkt auf ihnen, entfallen
                // sie; kreuzen sie eine Gegenrippe, die Verbindung oder eine Außenrippe, werden sie bis zur Berührung
                // gekürzt (verschweißen dort) oder entfallen, wenn sie dabei zu kurz würden.
                int nCounter = forced.Count;
                foreach (var own in holeRibs)
                {
                    if (taken.Contains(own)) continue;
                    double so = (own.Sa + own.Sb) / 2;
                    bool clash = SegDist(own.M, own.Tip, connRib.M, Q) < 1.5 * w;
                    for (int k = 0; k < nCounter && !clash; k++)
                    {
                        var f = forced[k];
                        if (own.Sb > f.Sa - w && own.Sa < f.Sb + w) clash = true;
                    }
                    if (clash) continue;
                    double full = own.D;
                    Action<V2, V2> trim = (p0, p1) =>
                    {
                        if (own.D <= 0 || SegDist(own.M, own.Tip, p0, p1) >= 1.3 * w) return;
                        double lo = 0, hiD = own.D;
                        for (int k = 0; k < 14; k++) { double mid = (lo + hiD) / 2; if (SegDist(own.M, own.M + own.N * mid, p0, p1) >= 1.3 * w) lo = mid; else hiD = mid; }
                        own.D = lo;
                    };
                    for (int k = 0; k < nCounter; k++) trim(forced[k].M, forced[k].Tip);
                    foreach (var orb in outerRibs) if (orb.Br == null && orb.D > 0) trim(orb.M, orb.Tip);
                    if (own.D < s.LineW / 2 + w) continue;   // ragt nicht mehr über die Wand: weglassen
                    forced.Add(own);
                }
                forced.Sort((x, y) => x.Sa.CompareTo(y.Sa));
                var merged = new List<Rib>(); double lastSb = -1;
                foreach (var rb in forced) { if (rb.Sa < lastSb + w - 1e-6) continue; merged.Add(rb); lastSb = rb.Sb; }

                // Keine Beinahe-Treffer: Zeigen eine Außenrippe und eine eigene Rippe der Lochwand aufeinander
                // und bleibt zwischen ihren Spitzen nur ein schmaler Spalt, werden beide bis zur Mitte verlängert
                // und verschweißt. Es gibt dann nur "verschweißt" oder "deutlich getrennt".
                // Hysterese: War die Rippe darunter schon verbunden, gilt ein um 1 mm größerer Spalt.
                if (s.NearGap > 0)
                {
                    double tolP = 1.5 * w + s.LayerH * Math.Tan(s.RibAngle * Math.PI / 180) + 0.05;
                    foreach (var orb in outerRibs)
                    {
                        if (orb.Br != null || orb.Kiss || orb.Span || orb.D <= 0 || orb.HitLoop != hi + 1) continue;
                        bool wasJoined = false;
                        foreach (var pm in pairPrev) if (V2.Dist(pm, orb.M) <= tolP) { wasJoined = true; break; }
                        double maxGap = s.NearGap + (wasJoined ? 1.0 : 0);
                        V2 tipO = orb.Tip;
                        Rib best = null; double bestGap = double.MaxValue; V2 bestT = tipO, bestN = orb.N;
                        foreach (var hr in merged)
                        {
                            // nur eigene Lochrippen, die der Außenrippe grob entgegen zeigen und noch frei sind
                            if (hr.Forced || hr.Welded || hr.D <= 0 || V2.Dot(hr.N, orb.N) > -0.5) continue;
                            // Spalt zwischen den Rippenenden (Spitzen ragen je w/2 über den Endpunkt)
                            double gap = V2.Dist(hr.Tip, tipO) - w;
                            if (gap > maxGap || gap >= bestGap) continue;
                            // Treffpunkt auf der Linie der Außenrippe, auf Höhe der Mitte zwischen den Spitzen
                            V2 mid = (tipO + hr.Tip) * 0.5;
                            V2 T = orb.M + orb.N * Math.Max(orb.D, V2.Dot(mid - orb.M, orb.N));
                            // Lochrippe zielt auf diesen Punkt; höchstens 35° Abweichung von ihrer Richtung
                            // (sie soll nahezu senkrecht auf der Lochwand bleiben)
                            V2 nh = (T - hr.M).Norm();
                            if (V2.Dot(nh, hr.N) < Math.Cos(35 * Math.PI / 180)) continue;
                            best = hr; bestGap = gap; bestT = T; bestN = nh;
                        }
                        if (best == null) continue;
                        // beide Spitzen treffen sich in T, je 0,15 w Überlappung
                        orb.D = V2.Dot(bestT - orb.M, orb.N) + 0.15 * w;
                        best.N = bestN;
                        best.D = V2.Dist(bestT, best.M) + 0.15 * w;
                        orb.Welded = true; best.Welded = true;
                        pairMem.Add(orb.M);   // nächste Schicht: gilt als verbunden (Hysterese)
                    }
                }
                jobs.Add(new HoleJob { Conn = connRib, Hole = hi, Rot = rot, Merged = merged, Dir = dir, Q = Q, ConnD = hl >= 0 ? th : 0 });
            }
            // Löcher untereinander: Eigene Rippen eines Lochs dürfen die Stege von Loch zu Loch, die Verbindung
            // eines anderen Lochs zur Außenwand und dessen Rippen nicht kreuzen -> bis zur Berührung kürzen
            // (verschweißen dort) oder weglassen, wenn sie dabei nicht mehr über die Wand ragen.
            if (jobs.Count > 1) TrimBetweenHoles(jobs, s);
            foreach (var j in jobs)
            {
                LimitGrowth(j.Merged, prevMem, maxGrow, search, startD, maxBridge);
                foreach (var rb in j.Merged) if (rb.D > 0) ribNew.Add(new RibMem { M = rb.M, N = rb.N, D = rb.D });
                int ph;
                j.Conn.Br.Inner = EmitRibs(j.Rot, j.Merged, null, w, s, out ph);
                placed += ph;
                // Verbindungsrippe stützt die Rippen darüber auf ganzer Länge
                ribNew.Add(new RibMem { M = j.Conn.M, N = j.Dir, D = j.ConnD });
            }

            // 4) Außenwand mit Rippen; die Verbindungsrippen laufen ins Loch
            LimitGrowth(outerRibs, prevMem, maxGrow, search, startD, maxBridge); // auch nachträglich verlängerte (überspannende) Rippen
            var plain = new List<Rib>();
            foreach (var rb in outerRibs) if (rb.Br == null && rb.D > 0) { plain.Add(rb); ribNew.Add(new RibMem { M = rb.M, N = rb.N, D = rb.D }); }
            ribMem.Clear(); ribMem.AddRange(ribNew);
            AddIslandBridges(plain, bridges, extra, w);
            int po;
            var st = EmitRibs(cl, plain, bridges, 0, s, out po);
            placed += po;
            return st;
        }

        /// <summary>Ein Loch einer Spiralschicht, fertig geplant, aber noch nicht als Pfad erzeugt.</summary>
        class HoleJob
        {
            public Rib Conn;          // Außenrippe, die als Verbindung ins Loch läuft
            public int Hole;          // Index des Lochs (region[Hole + 1])
            public List<V2> Rot;      // Lochwand, beginnend am Landepunkt der Verbindung
            public List<Rib> Merged;  // Rippen der Lochwand (Gegenrippen, eigene Rippen, Stege zu anderen Löchern)
            public V2 Dir, Q;         // Richtung der Verbindung und ihr Landepunkt auf der Lochwand
            public double ConnD;      // Länge der Verbindung (für die Stütze der Schicht darüber)
        }

        /// <summary>Löcher untereinander abgleichen: Jedes Loch plant seine Rippen für sich. Ein Steg von Loch zu Loch
        /// (geht vom Loch mit der kleineren Nummer aus) oder die Verbindung eines anderen Lochs zur Außenwand kann
        /// dabei eigene Rippen des anderen Lochs kreuzen – z. B. ein schräg über den schmalen Bereich zwischen zwei
        /// Löchern laufender Steg. Solche Rippen werden bis zur Berührung gekürzt (verschweißen dort, 1,3 Zugbreiten
        /// Mittenabstand wie überall) und entfallen, wenn sie danach nicht mehr über die Wand ragen. Stege,
        /// Gegenrippen und verschweißte Beinahe-Treffer bleiben, wie sie sind.
        /// Kreuzen sich zwei freie Rippen verschiedener Löcher, gibt immer die des Lochs mit der höheren Nummer nach
        /// (wie bei den Stegen) – unabhängig von der Reihenfolge der Löcher im Pfad. So wechselt die gekürzte Rippe
        /// nicht von Schicht zu Schicht, und keine Rippe wächst über eine Lücke darunter hinaus.</summary>
        static void TrimBetweenHoles(List<HoleJob> jobs, Settings s)
        {
            double w = s.RibW, touch = 1.3 * w, minKeep = s.LineW / 2 + w;
            Func<Rib, bool> fixedRib = rb => rb.Forced || rb.Welded || rb.Span;
            // erst die Löcher mit kleiner Nummer: ihre freien Rippen hängen dann nur von festen Rippen der anderen ab
            var order = new List<HoleJob>(jobs);
            order.Sort((x, y) => x.Hole.CompareTo(y.Hole));
            foreach (var j in order)
            {
                foreach (var own in j.Merged)
                {
                    if (own.D <= 0 || fixedRib(own)) continue;
                    var rb0 = own;
                    Action<V2, V2> trim = (p0, p1) =>
                    {
                        if (rb0.D <= 0 || SegDist(rb0.M, rb0.Tip, p0, p1) >= touch) return;
                        double lo = 0, hiD = rb0.D;
                        for (int k = 0; k < 14; k++) { double mid = (lo + hiD) / 2; if (SegDist(rb0.M, rb0.M + rb0.N * mid, p0, p1) >= touch) lo = mid; else hiD = mid; }
                        rb0.D = lo;
                    };
                    foreach (var o in order)
                    {
                        if (ReferenceEquals(o, j)) continue;
                        trim(o.Conn.M, o.Q);
                        // Loch mit höherer Nummer: nur seine festen Rippen zählen, seine freien geben nach
                        foreach (var rb in o.Merged) if (rb.D > 0 && (o.Hole < j.Hole || fixedRib(rb))) trim(rb.M, rb.Tip);
                    }
                    if (own.D < minKeep) own.D = 0;
                }
                j.Merged.RemoveAll(rb => rb.D <= 0);
            }
        }

        // ---------------- Schalenmodus: Mittelsteg + Kreuzrippen rechtwinklig dazu
        /// <summary>Für das ganze Teil fest: Richtung der Mittelebene (lange Achse), Ursprung, Einstiegsende.</summary>
        class ShellGeo
        {
            public V2 U = new V2(1, 0), O; public double Len; public int SeamSign = 1;
            public int RingN;        // Ring um ein Loch: Rippenzahl je Richtung der Schicht darunter (Gedächtnis)
            public V2? RingSeam;     // Ring: Spiralstart dieser Schicht (neben dem Kanal zum Loch)
        }

        /// <summary>Ring um ein Loch: geschlossene Mittellinie, überall gleich weit von Außen- und Lochwand. Strahlen vom
        /// Lochschwerpunkt aus (Start in Richtung dir0), auf jedem der Punkt gleichen Abstands. null, wenn die Form von der
        /// Lochmitte aus nicht sternförmig ist (jeder Strahl muss genau einmal die Lochwand und dann die Außenwand treffen).</summary>
        static List<V2> RingMid(List<V2> cl, List<V2> hc, V2 dir0)
        {
            V2 C = AreaCentroid(hc);
            if (!Inside(hc, C)) return null;
            var loops = new List<List<V2>> { cl, hc };
            const int NR = 360;
            double a0 = Math.Atan2(dir0.Y, dir0.X);
            var pts = new List<V2>(NR);
            for (int k = 0; k < NR; k++)
            {
                double th = a0 + 2 * Math.PI * k / NR;
                V2 d = new V2(Math.Cos(th), Math.Sin(th));
                var hits = LineHits(loops, C, d);
                double rh = -1, ro = -1; int nh = 0, no = 0;
                foreach (var hv in hits)
                {
                    if (hv.Key <= 1e-9) continue;
                    if (hv.Value == 1) { nh++; rh = hv.Key; } else { no++; ro = hv.Key; }
                }
                if (nh != 1 || no != 1 || ro <= rh) return null;
                double lo = rh, hi = ro;
                for (int it = 0; it < 16; it++)
                {
                    double r = (lo + hi) / 2; V2 p = C + d * r;
                    if (DistToLoop(cl, p) > DistToLoop(hc, p)) lo = r; else hi = r;
                }
                pts.Add(C + d * ((lo + hi) / 2));
            }
            return pts;
        }

        const double ShellStep = 0.25;   // Abstand der Stützstellen der Mittellinie (mm)

        /// <summary>Punkt der Kontur seitlich (+v) auf der Querlinie durch die Mitte der Länge entlang der Achse</summary>
        static bool ShellSide(List<V2> c, ShellGeo g, out V2 x)
        {
            V2 su = g.U, sv = new V2(-su.Y, su.X);
            x = new V2();
            double ta = double.MaxValue, tb = double.MinValue;
            foreach (var p in c) { double t = V2.Dot(p - g.O, su); ta = Math.Min(ta, t); tb = Math.Max(tb, t); }
            double tc = (ta + tb) / 2, best = double.MinValue; bool found = false;
            for (int i = 0; i < c.Count; i++)
            {
                V2 p = c[i], q = c[(i + 1) % c.Count];
                double tp = V2.Dot(p - g.O, su), tq = V2.Dot(q - g.O, su);
                if ((tp - tc) * (tq - tc) > 0 || Math.Abs(tq - tp) < 1e-12) continue;
                V2 xx = p + (q - p) * ((tc - tp) / (tq - tp));
                double d = V2.Dot(xx - g.O, sv);
                if (d > best) { best = d; x = xx; found = true; }
            }
            return found;
        }

        static ShellGeo ShellSetup(List<List<V2>> outlines, Settings s)
        {
            var g = new ShellGeo();
            List<V2> big = outlines[0]; double ba = 0;
            foreach (var o in outlines) { double a = Math.Abs(Area(o)); if (a > ba) { ba = a; big = o; } }
            V2 C = AreaCentroid(big); g.O = C;
            // Flächenträgheit -> lange Achse des Querschnitts
            double sxx = 0, syy = 0, sxy = 0, A2 = 0;
            for (int i = 0, n = big.Count; i < n; i++)
            {
                V2 p = big[i] - C, q = big[(i + 1) % n] - C;
                double a = p.X * q.Y - q.X * p.Y; A2 += a;
                sxx += a * (p.X * p.X + p.X * q.X + q.X * q.X);
                syy += a * (p.Y * p.Y + p.Y * q.Y + q.Y * q.Y);
                sxy += a * (p.X * q.Y + 2 * p.X * p.Y + 2 * q.X * q.Y + q.X * p.Y);
            }
            double ix = sxx / 12, iy = syy / 12, ixy = sxy / 24;
            if (A2 < 0) { ix = -ix; iy = -iy; ixy = -ixy; }
            double tr = ix + iy, df = Math.Sqrt((ix - iy) * (ix - iy) + 4 * ixy * ixy);
            // fast rund (Kreis, Quadrat): keine eindeutige lange Achse -> entlang X
            if (tr > 0 && df / tr > 0.05) { double th = 0.5 * Math.Atan2(2 * ixy, ix - iy); g.U = new V2(Math.Cos(th), Math.Sin(th)); }
            double t0; double[] mid, half; bool[] ok;
            MidStations(big, g.O, g.U, ShellStep, out t0, out mid, out half, out ok);
            int m = mid.Length;
            g.Len = m * ShellStep;
            // Spiralstart an das dünnere Ende (beim Profil die Hinterkante): dort gibt es keine Rippen
            if (m > 10)
            {
                double ha = 0, hb = 0; int k = Math.Max(1, m / 10);
                for (int j = 0; j < k; j++) { if (ok[j]) ha = Math.Max(ha, half[j]); if (ok[m - 1 - j]) hb = Math.Max(hb, half[m - 1 - j]); }
                g.SeamSign = hb < ha ? 1 : -1;
            }
            return g;
        }

        /// <summary>Spiralstart im Schalenmodus: am Ende der Form entlang der Achse (Seite g.SeamSign). Dort setzen
        /// keine Rippen an – sonst muss eine Rippe, die über den Start wandert, geteilt und verschoben werden und
        /// verliert ihre Stütze darunter. Bei einer stumpfen Kante: Mitte der Kante (bleibt von Schicht zu Schicht ruhig).</summary>
        static bool ShellEnd(List<V2> c, ShellGeo g, out V2 x)
        {
            V2 u = g.U * g.SeamSign, v = new V2(-g.U.Y, g.U.X);
            x = new V2(); int n = c.Count; if (n < 3) return false;
            double tmax = double.MinValue;
            foreach (var p in c) tmax = Math.Max(tmax, V2.Dot(p - g.O, u));
            double vs = 0; int cnt = 0;
            foreach (var p in c) if (V2.Dot(p - g.O, u) >= tmax - 0.3) { vs += V2.Dot(p - g.O, v); cnt++; }
            double vm = vs / Math.Max(1, cnt), best = double.MinValue; bool found = false;
            for (int i = 0; i < n; i++)
            {
                V2 p = c[i], q = c[(i + 1) % n];
                double vp = V2.Dot(p - g.O, v) - vm, vq = V2.Dot(q - g.O, v) - vm;
                if (vp * vq > 0 || Math.Abs(vq - vp) < 1e-12) continue;
                V2 xx = p + (q - p) * (-vp / (vq - vp));
                double t = V2.Dot(xx - g.O, u);
                if (t > best) { best = t; x = xx; found = true; }
            }
            return found;
        }

        /// <summary>Mittellinie quer zur Achse u: an Stützstellen t = j·step (fest im Raum) die Mitte zwischen
        /// kleinster und größter Kontur-Koordinate senkrecht zu u (bei einem Profil = Wölbungslinie), geglättet.</summary>
        static void MidStations(List<V2> c, V2 O, V2 u, double step, out double t0, out double[] mid, out double[] half, out bool[] ok)
        {
            V2 v = new V2(-u.Y, u.X);
            int n = c.Count; var tc = new double[n]; var vc = new double[n];
            double tmin = double.MaxValue, tmax = double.MinValue;
            for (int i = 0; i < n; i++)
            {
                tc[i] = V2.Dot(c[i] - O, u); vc[i] = V2.Dot(c[i] - O, v);
                tmin = Math.Min(tmin, tc[i]); tmax = Math.Max(tmax, tc[i]);
            }
            int j0 = (int)Math.Ceiling(tmin / step), j1 = (int)Math.Floor(tmax / step);
            int m = Math.Max(0, j1 - j0 + 1); t0 = j0 * step;
            var lo = new double[m]; var hi = new double[m];
            for (int j = 0; j < m; j++) { lo[j] = double.MaxValue; hi[j] = double.MinValue; }
            for (int i = 0; i < n; i++)
            {
                int i2 = (i + 1) % n;
                double a = tc[i], b = tc[i2];
                if (Math.Abs(b - a) < 1e-12) continue;
                double ta = Math.Min(a, b), tb = Math.Max(a, b);
                int ja = Math.Max(0, (int)Math.Ceiling((ta - t0) / step - 1e-9)), jb = Math.Min(m - 1, (int)Math.Floor((tb - t0) / step + 1e-9));
                for (int j = ja; j <= jb; j++)
                {
                    double f = (t0 + j * step - a) / (b - a);
                    if (f < 0 || f > 1) continue;
                    double vv = vc[i] + f * (vc[i2] - vc[i]);
                    if (vv < lo[j]) lo[j] = vv;
                    if (vv > hi[j]) hi[j] = vv;
                }
            }
            var raw = new double[m]; half = new double[m]; ok = new bool[m];
            for (int j = 0; j < m; j++)
            {
                ok[j] = hi[j] > lo[j];
                if (ok[j]) { raw[j] = (lo[j] + hi[j]) / 2; half[j] = (hi[j] - lo[j]) / 2; }
            }
            // glätten (± 1 mm, nur über zusammenhängende Stellen)
            mid = new double[m];
            for (int j = 0; j < m; j++)
            {
                if (!ok[j]) continue;
                double sum = raw[j]; int cnt = 1;
                for (int k = 1; k <= 4 && j - k >= 0 && ok[j - k]; k++) { sum += raw[j - k]; cnt++; }
                for (int k = 1; k <= 4 && j + k < m && ok[j + k]; k++) { sum += raw[j + k]; cnt++; }
                mid[j] = sum / cnt;
            }
        }

        /// <summary>Schalenmodus: Die Mittellinie des Querschnitts (bei einem Profil die Wölbungslinie) wird nicht
        /// gedruckt, sie ist nur Richtschnur. Von beiden Seiten der Außenwand laufen Rippen rechtwinklig zu ihr bis
        /// an sie heran und verschweißen dort mit der Gegenrippe von der anderen Seite. Ihre Lage wandert je Schicht
        /// in zwei Richtungen entlang der Mittellinie -> Kreuzrippen (Rauten), von der Mittelebene aus gesehen.
        /// Gibt null zurück, wenn die Form dafür nicht passt (dann normale Kreuzrippen).</summary>
        /// <summary>Schnittpunkte der Geraden o + s·d mit allen Linienzügen: (s, Index des Linienzugs), nach s sortiert</summary>
        static List<KeyValuePair<double, int>> LineHits(List<List<V2>> loops, V2 o, V2 d)
        {
            var res = new List<KeyValuePair<double, int>>();
            for (int li = 0; li < loops.Count; li++)
            {
                var p = loops[li];
                for (int i = 0; i < p.Count; i++)
                {
                    V2 a = p[i], b = p[(i + 1) % p.Count], e = b - a;
                    double den = d.X * e.Y - d.Y * e.X;
                    if (Math.Abs(den) < 1e-12) continue;
                    V2 ao = a - o;
                    double t = (ao.X * e.Y - ao.Y * e.X) / den, uu = (ao.X * d.Y - ao.Y * d.X) / den;
                    if (uu < 0 || uu >= 1) continue;
                    res.Add(new KeyValuePair<double, int>(t, li));
                }
            }
            res.Sort((x, y) => x.Key.CompareTo(y.Key));
            // doppelte Treffer (genau auf einem Eckpunkt) entfernen
            for (int i = res.Count - 1; i > 0; i--)
                if (res[i].Value == res[i - 1].Value && res[i].Key - res[i - 1].Key < 1e-7) res.RemoveAt(i);
            return res;
        }

        /// <summary>Liegt p im Material (innerhalb der Außenwand, außerhalb aller Löcher)?</summary>
        static bool MaterialAt(List<V2> cl, List<List<V2>> holes, V2 p)
        {
            if (!Inside(cl, p)) return false;
            foreach (var h in holes) if (Inside(h, p)) return false;
            return true;
        }

        /// <summary>Schalenmodus mit Löchern: Querrippen nur in den Bereichen neben bzw. zwischen den Löchern (je Bereich
        /// von..bis entlang der Achse U ab O). Die Augen bekommen normale Kreuzrippen mit eigenen Rippen der Lochwand
        /// (SpiralLayer).</summary>
        class ShellZone { public List<Rib> Ribs = new List<Rib>(); public List<double[]> Iv = new List<double[]>(); public V2 U, O; }

        /// <summary>Schalenmodus mit Löchern: Normale Außenrippen im Bereich der Querrippen weglassen, Außenrippen daneben
        /// bis zur Berührung kürzen (verschweißen dort), dann die Querrippen einfügen.</summary>
        static void MergeShellZone(List<Rib> outerRibs, ShellZone zone, Settings s)
        {
            double w = s.RibW, minD = s.LineW / 2 + w, touch = 1.3 * w;
            outerRibs.RemoveAll(rb => { double t = V2.Dot(rb.M - zone.O, zone.U); return zone.Iv.Exists(iv => t >= iv[0] - w && t <= iv[1] + w); });
            foreach (var orb in outerRibs)
            {
                if (orb.D <= 0) continue;
                foreach (var sr in zone.Ribs)
                {
                    // Füße auf der Wand dürfen sich nicht überlappen
                    if (orb.Sb > sr.Sa - w && orb.Sa < sr.Sb + w) { orb.D = 0; break; }
                    if (SegDist(orb.M, orb.Tip, sr.M, sr.Tip) >= touch) continue;
                    double lo = 0, hiD = orb.D;
                    for (int k = 0; k < 14; k++) { double mid = (lo + hiD) / 2; if (SegDist(orb.M, orb.M + orb.N * mid, sr.M, sr.Tip) >= touch) lo = mid; else hiD = mid; }
                    orb.D = lo >= minD ? lo : 0;
                    orb.Kiss = false; orb.Span = false;
                    if (orb.D <= 0) break;
                }
            }
            outerRibs.RemoveAll(rb => rb.D <= 0);
            foreach (var sr in zone.Ribs) { sr.Shell = true; outerRibs.Add(sr); }
            outerRibs.Sort((x, y) => x.Sa.CompareTo(y.Sa));
        }

        static Stroke SpiralShell(List<V2> cl, List<List<V2>> holeCl, List<List<V2>> region, double z, Settings s, ShellGeo g, List<RibMem> ribMem, bool limitGrowth, Layer layer, out int placed,
                                  out ShellZone zoneOut, List<Bridge> extra = null)
        {
            placed = 0; LogZ = z; zoneOut = null;
            List<RibMem> prevMem = limitGrowth ? ribMem : null;
            double w = s.RibW, ww = s.LineW;
            var S = ArcLengths(cl); double P = S[cl.Count];
            // Wachstumswinkel (eigene Einstellung im Schalenmodus): so viel darf eine Rippe je Schicht länger werden.
            // Die Prüfung der Stütze darunter rastet in 0,1-mm-Schritten -> 0,1 mm Zugabe, damit geplantes Wachstum
            // genau in diesem Winkel nicht doch noch gekürzt wird.
            double grow = s.LayerH * Math.Tan(Math.Min(85, Math.Max(5, s.ShellGrow)) * Math.PI / 180);
            double maxGrow = grow + 0.1;
            // Stütze durch die Rippe darunter: Eine Rippe ist 2 Züge breit (± w um ihre Mittellinie). Sie trägt die
            // neue Rippe, solange deren Rand höchstens um den zulässigen Überhang einer Schicht über ihren Rand ragt:
            // seitlicher Versatz bis 2 w + maxGrow. (Nach einer Kreuzung trennen sich zusammengelegte Rippen um bis zu
            // ~1 mm – vorher galten sie dann als ungestützt und mussten von der Wand aus neu wachsen.)
            double search = 2 * w + grow + 0.02;
            double startD = ww / 2 + grow;
            double maxBridge = Math.Max(1.0, s.NearGap + 1);
            var ribNew = new List<RibMem>();
            var loop = new List<List<V2>> { cl };
            V2 u = g.U, v = new V2(-u.Y, u.X);
            if (holeCl == null) holeCl = new List<List<V2>>();
            // Option „Löcher nur aussparen“: Die Lochwand wird nicht gedruckt und der Pfad läuft nicht ins Loch. Die
            // Querrippen gehen wie ohne Loch von vorne bis hinten durch und werden nur dort gekürzt bzw. weggelassen,
            // wo sie ins Loch ragen würden (Aussparung, z. B. für ein Holmrohr).
            // (Angewendet erst nach der Entscheidung für den Ring: Hat die Form neben dem Loch keinen Platz für Querrippen
            // – z. B. ein Rohr –, bleibt es beim Ring um das Loch.)
            List<List<V2>> cutHoles = null;
            bool wantCut = s.ShellHoleCut > 0.5 && holeCl.Count > 0 && region != null && region.Count > 1;
            bool zoneMode = holeCl.Count > 0;
            var allLoops = new List<List<V2>> { cl }; allLoops.AddRange(holeCl);
            // Ring: genau ein Loch, und zwischen Loch und Außenwand ist nicht genug Länge für Querrippen zu einer Achse
            // (z. B. Sechseck oder Rohr mit großem Loch) -> geschlossene Mittellinie rund um das Loch
            bool ring = false; g.RingSeam = null;
            List<V2> hRot0 = null; double[] hRotS0 = null; double hEndTrim0 = 0, ringL = 0, rStep = 0, hLen = 1; Bridge holeBr0 = null; V2[] chanSeg = null;
            List<V2> hcl0 = null;

            // 1) Mittellinie dieser Schicht; gültig, wo der Steg (± w) mit Abstand zur Wand hineinpasst
            double step = ShellStep, t0; double[] mid, half; bool[] ok;
            MidStations(cl, g.O, u, step, out t0, out mid, out half, out ok);
            int m = mid.Length;
            var Mp = new V2[m]; var good = new bool[m];
            double thr = 0.9 * w + ww / 2;
            for (int j = 0; j < m; j++)
            {
                if (!ok[j] || half[j] < thr) continue;
                Mp[j] = g.O + u * (t0 + j * step) + v * mid[j];
                good[j] = Inside(cl, Mp[j]) && DistToLoop(cl, Mp[j]) >= thr;
            }
            int bi0 = -1, bi1 = -2;
            for (int j = 0; j < m; )
            {
                if (!good[j]) { j++; continue; }
                int e = j; while (e + 1 < m && good[e + 1]) e++;
                if (e - j > bi1 - bi0) { bi0 = j; bi1 = e; }
                j = e + 1;
            }
            // Kein durchgehender Mittelsteg über den größten Teil der Länge möglich (Form nicht länglich,
            // verzweigt oder zu klein): diese Schicht bekommt normale Kreuzrippen (Rückgabe null)
            if (bi1 - bi0 < 4 || bi1 - bi0 + 1 < 0.6 * m) { if (holeCl.Count == 1) ring = true; else return null; }
            int runBi0 = bi0, runBi1 = bi1;   // durchgehender Teil der Mittellinie (ohne Rücksicht auf Löcher)
            // Mit Löchern: Mittellinie nur zwischen den Löchern, mit Abstand für die Rippen der Lochwand (Innenwand).
            // Um die Löcher herum gibt es normale Kreuzrippen (Außenrippen + eigene Rippen der Lochwand).
            var zones = new List<int[]>();   // Bereiche mit Querrippen (Stationen von..bis), nur mit Löchern
            var zoneT = new List<double[]>();   // dieselben Bereiche als Lage t entlang der Achse (an den Enden bis zur Spitze)
            if (zoneMode && !ring)
            {
                double clr =(s.InnerRibs >= 0.5 ? Math.Max(0, s.RibDepth) : 0) + 1.5 * w + 0.3;
                var bad = new bool[m];
                foreach (var hc in holeCl)
                {
                    double ha = double.MaxValue, hb = double.MinValue;
                    foreach (var p in hc) { double tp = V2.Dot(p - g.O, u); ha = Math.Min(ha, tp); hb = Math.Max(hb, tp); }
                    for (int j = 0; j < m; j++) { double tj = t0 + j * step; if (tj >= ha - clr && tj <= hb + clr) bad[j] = true; }
                }
                // Alle Bereiche neben den Löchern, in die wenigstens ein Rippenabstand passt, bekommen Querrippen –
                // nicht nur der längste (Profil mit Loch: Nasen- und Endleistenseite; Pleuel: zwischen den Augen).
                for (int j = bi0; j <= bi1; )
                {
                    if (bad[j]) { j++; continue; }
                    int e = j; while (e + 1 <= bi1 && !bad[e + 1]) e++;
                    if (e - j >= 4 && (e - j) * step >= Math.Max(1, s.RibSpacing)) zones.Add(new[] { j, e });
                    j = e + 1;
                }
                // nirgends Platz für wenigstens einen Rippenabstand: ganz normale Kreuzrippen
                if (zones.Count == 0) { if (holeCl.Count == 1) ring = true; else return null; }
                else
                {
                    // Lage der Bereiche entlang der Achse. Ein Bereich, der nicht an einem Loch, sondern am Ende der Form
                    // endet (Nase, Endleiste), reicht wie ohne Löcher bis zur Spitze des Querschnitts.
                    int ok0 = 0, ok1 = m - 1;
                    while (ok0 < m && !ok[ok0]) ok0++;
                    while (ok1 >= 0 && !ok[ok1]) ok1--;
                    foreach (var zn in zones)
                        zoneT.Add(new[] { t0 + (zn[0] == bi0 ? Math.Min(bi0, ok0) : zn[0]) * step, t0 + (zn[1] == bi1 ? Math.Max(bi1, ok1) : zn[1]) * step });
                    bi0 = zones[0][0]; bi1 = zones[zones.Count - 1][1];
                }
            }
            if (ring) zoneMode = false;
            // „Löcher nur aussparen“: keine Bereiche um die Löcher, Querrippen über die ganze Länge; Löcher nur ausgespart
            if (wantCut && !ring)
            {
                cutHoles = region.GetRange(1, region.Count - 1);
                holeCl = new List<List<V2>>();
                allLoops.RemoveRange(1, allLoops.Count - 1);
                zoneMode = false; zones.Clear(); zoneT.Clear();
                bi0 = runBi0; bi1 = runBi1;
            }
            var Tn = new V2[m]; var Nn = new V2[m];
            var guide = new List<V2>();
            if (!ring)
            {
                // Richtung der Mittellinie über ± 3 mm gemittelt: Rippen stehen ruhig rechtwinklig zum Steg,
                // auch wenn die Mittellinie kleine Knicke hat
                int kw = Math.Max(1, (int)Math.Round(3.0 / step));
                for (int j = bi0; j <= bi1; j++)
                {
                    V2 a = Mp[Math.Max(bi0, j - kw)], b = Mp[Math.Min(bi1, j + kw)];
                    Tn[j] = (b - a).Norm(); Nn[j] = Tn[j].LeftNormal();
                }
                if (zoneMode)
                {
                    // nur die Bereiche mit Querrippen zeigen, getrennt durch einen NaN-Punkt
                    foreach (var zn in zones)
                    {
                        if (guide.Count > 0) guide.Add(new V2(double.NaN, double.NaN));
                        for (int j = zn[0]; j <= zn[1]; j++) guide.Add(Mp[j]);
                    }
                }
                else for (int j = bi0; j <= bi1; j++) guide.Add(Mp[j]);
            }
            else
            {
                // Ring: Inseln (Opferbrücke) passen nicht zum hier neu gelegten Spiralstart -> normale Kreuzrippen
                if (extra != null && extra.Count > 0) return null;
                var hcl = holeCl[0];
                if (hcl.Count < 3) return null;
                var rp = RingMid(cl, hcl, u * g.SeamSign);
                if (rp == null) return null;
                // gleichmäßig abtasten, ± 1 mm glätten, Richtung über ± 3 mm (alles ringsum geschlossen)
                var rS = ArcLengths(rp); ringL = rS[rp.Count];
                m = Math.Max(12, (int)Math.Round(ringL / step)); rStep = ringL / m;
                var rawP = new V2[m];
                for (int j = 0; j < m; j++) { V2 nn0; PointAt(rp, rS, j * rStep, out rawP[j], out nn0); }
                Mp = new V2[m]; Tn = new V2[m]; Nn = new V2[m];
                int ks = Math.Max(1, (int)Math.Round(1.0 / rStep)), kw = Math.Max(1, (int)Math.Round(3.0 / rStep));
                for (int j = 0; j < m; j++)
                {
                    V2 sum = new V2(0, 0);
                    for (int k = -ks; k <= ks; k++) sum = sum + rawP[((j + k) % m + m) % m];
                    Mp[j] = sum * (1.0 / (2 * ks + 1));
                }
                for (int j = 0; j < m; j++)
                {
                    V2 a = Mp[((j - kw) % m + m) % m], b = Mp[(j + kw) % m];
                    Tn[j] = (b - a).Norm(); Nn[j] = Tn[j].LeftNormal();
                    if (j % 8 == 0 && (DistToLoop(cl, Mp[j]) < thr || DistToLoop(hcl, Mp[j]) < thr)) return null;   // Ring zu schmal
                }
                bi0 = 0; bi1 = m - 1;
                for (int j = 0; j < m; j++) guide.Add(Mp[j]);
                guide.Add(Mp[0]);
                hcl0 = hcl; hLen = Math.Max(1e-6, ArcLengths(hcl)[hcl.Count]);
            }
            // Ring: Lage auf der geschlossenen Mittellinie -> Punkt und Querrichtung
            Func<double, V2[]> RingPt = t =>
            {
                double fj = Mod(t, ringL) / rStep; int j = ((int)Math.Floor(fj)) % m, j1 = (j + 1) % m;
                double fx = fj - Math.Floor(fj);
                return new[] { Mp[j] * (1 - fx) + Mp[j1] * fx, (Nn[j] * (1 - fx) + Nn[j1] * fx).Norm() };
            };
            // Ring: Kanal zum Loch auf der Querlinie (Qc, nc). Er ersetzt dort eine Rippenverbindung (beide Hälften) und
            // wandert mit ihr. Der Pfad läuft darin zum Loch, umrundet es mit den Rippenhälften der Lochwand und kommt
            // daneben zurück. Der Spiralstart liegt direkt am Kanal (wandert mit), so muss keine Rippe über ihn hinweg.
            Func<V2, V2, bool> MakeChan = (Qc, nc) =>
            {
                var hh = LineHits(allLoops, Qc, nc);
                int ci = -1;
                for (int i = 0; i + 1 < hh.Count; i++)
                    if (hh[i].Key < 0 && hh[i + 1].Key > 0 && hh[i].Value != hh[i + 1].Value) { ci = i; break; }
                if (ci < 0) return false;
                bool outerFirst = hh[ci].Value == 0;
                V2 Wo = Qc + nc * (outerFirst ? hh[ci].Key : hh[ci + 1].Key);
                V2 Wh = Qc + nc * (outerFirst ? hh[ci + 1].Key : hh[ci].Key);
                V2 toHole = (Wh - Wo).Norm();
                double sWo = ProjectArc(cl, S, Wo); V2 pw0, nW0; PointAt(cl, S, sWo, out pw0, out nW0);
                double hwo = (w / 2) / Math.Max(0.26, Math.Abs(V2.Dot(nW0, toHole)));
                cl = RotateAtArc(cl, S, sWo - hwo - 0.05);
                S = ArcLengths(cl); P = S[cl.Count]; allLoops[0] = cl; loop[0] = cl;
                sWo = ProjectArc(cl, S, Wo);
                if (sWo > P / 2) sWo -= P;   // knapp hinter den Anfang projiziert
                sWo = Math.Max(hwo + 0.02, Math.Min(P - hwo - 0.02, sWo));
                V2 Ao, Bo, nn1; PointAt(cl, S, sWo - hwo, out Ao, out nn1); PointAt(cl, S, sWo + hwo, out Bo, out nn1);
                var Sh = ArcLengths(hcl0);
                double hq = ProjectArc(hcl0, Sh, Wh); V2 pwh, nWh; PointAt(hcl0, Sh, hq, out pwh, out nWh);
                double hwh = (w / 2) / Math.Max(0.26, Math.Abs(V2.Dot(nWh, toHole)));
                hRot0 = RotateAtArc(hcl0, Sh, hq + hwh); hRotS0 = ArcLengths(hRot0); hEndTrim0 = 2 * hwh;
                holeBr0 = new Bridge { Sa = sWo - hwo, Sb = sWo + hwo, A = Ao, B = Bo };
                chanSeg = new[] { Wo, Wh };
                ribNew.Add(new RibMem { M = (Ao + Bo) * 0.5, N = toHole, D = V2.Dist(Wo, Wh) });   // Kanal stützt die Schicht darüber
                g.RingSeam = cl[0];
                return true;
            };
            if (ring && s.RibSpacing <= 0 && !MakeChan(Mp[0], Nn[0])) return null;

            // 2) Die Mittellinie wird nicht gedruckt – sie ist nur Richtschnur für die Rippen (zur Kontrolle
            //    in der Schichtansicht durchscheinend eingezeichnet)
            if (layer != null) layer.Guide = guide;

            // 3) Rippenlagen entlang der Achse: Richtung A wandert vorwärts, B rückwärts (je Schicht h·tan)
            var ribs = new List<Rib>();
            double zT0 = t0 + bi0 * step, zT1 = t0 + bi1 * step;   // Bereich der Querrippen (nur mit Löchern genutzt)
            if (s.RibSpacing > 0)
            {
                double tanA = Math.Tan(s.RibAngle * Math.PI / 180), Sp = Math.Max(1, s.RibSpacing), sh = z * tanA;
                // Rippen auch vor/hinter dem gültigen Teil der Mittellinie (Mittellinie dort gerade verlängert), bis
                // zur Spitze des Querschnitts: Sonst tauchen an der Profilnase laufend Rippen ohne Rippe darunter auf
                // und müssen von der Wand aus neu wachsen. Zu kurze Rippen fallen unten ohnehin weg.
                var pos = new List<KeyValuePair<double, double>>();
                int chanIdx = -1;
                if (!ring)
                {
                int ok0 = 0, ok1 = m - 1;
                while (ok0 < m && !ok[ok0]) ok0++;
                while (ok1 >= 0 && !ok[ok1]) ok1--;
                double tLo = t0 + Math.Min(bi0, ok0) * step, tHi = t0 + Math.Max(bi1, ok1) * step;
                if (zoneMode) { tLo = zoneT[0][0]; tHi = zoneT[zoneT.Count - 1][1]; }   // nur neben/zwischen den Löchern
                // je Rippe: Lage t und Abstand (entlang der Achse) bis zur nächsten Kreuzung mit der Gegenrichtung.
                // A wandert nach +t und trifft die nächste B-Rippe davor, B wandert nach −t und trifft die nächste A-Rippe.
                // Muster um eine Viertel-Teilung verschoben (tp = t − Sp/4): A bei k·Sp + sh, B bei (k+½)·Sp − sh ist
                // spiegelsymmetrisch um tp = Sp/4 – so liegt die Spiegelebene des Musters genau im Schwerpunkt der Form
                // (t = 0). Symmetrische Teile (Box, Canopy) bekommen dadurch auch innen spiegelbildliche Rippen.
                // (Mit Löchern bleibt es beim bisherigen Muster: Dort landeten mit der Verschiebung öfter Querrippen am Rand
                // des Bereichs zwischen den Löchern, die neu anwachsen mussten – Pleuel: 6 % statt 1 % gekürzte Rippen.)
                double tc = zoneMode ? 0 : 0.25 * Sp;
                for (int k = (int)Math.Floor((tLo - tc - sh) / Sp) - 1; k <= (int)Math.Ceiling((tHi - tc - sh) / Sp) + 1; k++)
                { double tp = k * Sp + sh, t = tp + tc; if (t >= tLo && t <= tHi) pos.Add(new KeyValuePair<double, double>(t, Mod(0.5 * Sp - sh - tp, Sp))); }
                for (int k = (int)Math.Floor((tLo - tc + sh) / Sp) - 1; k <= (int)Math.Ceiling((tHi - tc + sh) / Sp) + 1; k++)
                { double tp = (k + 0.5) * Sp - sh, t = tp + tc; if (t >= tLo && t <= tHi) pos.Add(new KeyValuePair<double, double>(t, Mod(tp - sh, Sp))); }
                // mehrere Bereiche neben den Löchern: nur Lagen innerhalb eines Bereichs
                if (zoneMode) pos.RemoveAll(pk => !zoneT.Exists(iv => pk.Key >= iv[0] && pk.Key <= iv[1]));
                pos.Sort((p1, p2) => p1.Key.CompareTo(p2.Key));
                }
                else
                {
                    // Ring: ganze Zahl Rippen je Richtung rundum (Abstand leicht angepasst); die Zahl ändert sich erst, wenn
                    // der Umfang der Mittellinie deutlich (3/4 Rippenabstand) davon abweicht -> ruhiges Muster
                    double rawN = ringL / Sp; int nR = Math.Max(3, (int)Math.Round(rawN));
                    if (g.RingN >= 3 && Math.Abs(rawN - g.RingN) < 0.75) nR = g.RingN;
                    g.RingN = nR; Sp = ringL / nR;
                    var pr = new List<KeyValuePair<double, double>>();
                    for (int k = 0; k < nR; k++)
                    {
                        double ta = k * Sp + sh; pr.Add(new KeyValuePair<double, double>(Mod(ta, ringL), Mod(0.5 * Sp - sh - ta, Sp)));
                        double tb = (k + 0.5) * Sp - sh; pr.Add(new KeyValuePair<double, double>(Mod(tb, ringL), Mod(tb - sh, Sp)));
                    }
                    pr.Sort((p1, p2) => p1.Key.CompareTo(p2.Key));
                    // nach der größten Lücke beginnen (dort liegt sicher keine Kreuzung) und fortlaufend zählen
                    int gi = 0; double gBest = -1;
                    for (int i = 0; i < pr.Count; i++)
                    {
                        double gap = i == 0 ? pr[0].Key + ringL - pr[pr.Count - 1].Key : pr[i].Key - pr[i - 1].Key;
                        if (gap > gBest) { gBest = gap; gi = i; }
                    }
                    double chanKey = Mod(sh, ringL), cBest = double.MaxValue;   // Kanal: Rippe k = 0 der Richtung A
                    for (int i = 0; i < pr.Count; i++)
                    {
                        int q = (gi + i) % pr.Count;
                        pos.Add(new KeyValuePair<double, double>(pr[q].Key + (q < gi ? ringL : 0), pr[q].Value));
                        double dk = Math.Abs(pr[q].Key - chanKey); dk = Math.Min(dk, ringL - dk);
                        if (dk < cBest) { cBest = dk; chanIdx = i; }
                    }
                }
                // Kreuzung: Kommen sich zwei Rippen näher als eine Rippenbreite (2 w), werden sie nicht zu einer
                // zusammengelegt, sondern direkt nebeneinander gelegt (Mitte ± w). So bewegt sich jede Rippe stetig
                // weiter und hat immer ihre Vorgängerin direkt darunter – nach dem Zusammenlegen sprangen die beiden
                // beim Auseinandergehen seitlich weg und mussten von der Wand aus neu wachsen.
                var tl = new List<double>(); var cross = new List<double>();
                // Ring: Die Lochwand ist kürzer als die Mittellinie, nebeneinanderliegende Rippen rücken dort zusammen ->
                // auf der Mittellinie um das Umfangsverhältnis weiter auseinander legen, damit sich ihre Füße nicht überlappen
                double pushW = ring ? w * Math.Max(1, ringL / hLen) : w;
                foreach (var pk in pos)
                {
                    double p = pk.Key;
                    int last = tl.Count - 1;
                    if (last >= 0 && p - tl[last] < 2 * pushW)
                    {
                        double tm = (tl[last] + p) / 2;
                        tl[last] = tm - pushW - 0.01; tl.Add(tm + pushW + 0.01);
                    }
                    else tl.Add(p);
                    cross.Add(pk.Value);
                }
                // Ring: Kanal zum Loch an Stelle dieser Rippenverbindung (immer voll durchgehend, kein Leichtbau)
                if (ring)
                {
                    if (chanIdx < 0) return null;
                    var cq = RingPt(tl[chanIdx]);
                    if (!MakeChan(cq[0], cq[1])) return null;
                }
                // Leichtbau-Rippen: Die beiden Hälften einer Querrippe verbinden sich nur an den Kreuzungen. Direkt
                // nach einer Kreuzung werden sie sofort kürzer (bis auf den eingestellten Rest), danach wachsen sie
                // nur so schnell nach, wie der Überhang es erlaubt, und sind zur nächsten Kreuzung wieder voll lang.
                double light = Math.Max(0, Math.Min(1, s.ShellLight / 100));
                bool useLight = light > 0 && s.RibAngle >= 1;
                // Länge, die je mm Abstand zur Kreuzung nachwachsen darf: genau im eingestellten Wachstumswinkel
                double growPerMm = grow / Math.Max(1e-6, 2 * tanA * s.LayerH);
                // nach der Kreuzung so viele Schichten verbunden bleiben (in mm relativer Wanderung beider Rippen)
                int connectLayers = s.KissStagger > 0.5 ? 6 : 2;
                double connectW = connectLayers * 2 * tanA * s.LayerH + 1e-6;
                // kürzeste Länge zwischen den Kreuzungen: "Rippen leichter" = wie weit (in %) von voller Länge bis hinunter zur
                // Mindesttiefe gekürzt wird (100 % = genau auf die Mindesttiefe, 0 mm Mindesttiefe = Rippe verschwindet)
                Func<double, double> MinLen = full =>
                {
                    double minL = Math.Min(full, ww / 2 + Math.Max(0, s.ShellMinDepth));
                    return minL + (full - minL) * (1 - light);
                };
                Func<double, double, double> lightCap = (full, distX) =>
                    Math.Min(full, Math.Max(MinLen(full), full - distX * growPerMm));
                var station = new Dictionary<Rib, int>();   // beide Hälften einer Verbindung (gegenüberliegende Wände) gehören zusammen
                int layerNo = (int)Math.Round(z / Math.Max(0.01, s.LayerH));
                int intervalId = 0;
                for (int ti = 0; ti < tl.Count; ti++)
                {
                    double t = tl[ti];
                    V2 Q, nq;
                    if (!ring)
                    {
                    double fj = (t - t0) / step; int j = Math.Max(bi0, Math.Min(bi1 - 1, (int)Math.Floor(fj)));
                    double fx = fj - j, f = Math.Max(0, Math.Min(1, fx));
                    // außerhalb des gültigen Teils: Mittellinie geradlinig verlängert (fx < 0 bzw. > 1)
                    Q = Mp[j] * (1 - fx) + Mp[j + 1] * fx;
                    nq = (Nn[j] * (1 - f) + Nn[j + 1] * f).Norm();
                    if ((fx < 0 || fx > 1) && (!Inside(cl, Q) || DistToLoop(cl, Q) < ww / 2)) continue;
                    }
                    else
                    {
                        if (ti == chanIdx) continue;   // dort liegt der Kanal
                        var rq = RingPt(t); Q = rq[0]; nq = rq[1];
                    }
                    // Querlinie mit allen Wänden schneiden (Außenwand und Lochwände). Jeder Abschnitt im Material ist eine
                    // Verbindung zweier gegenüberliegender Wände: von beiden Seiten eine Rippenhälfte, Treffpunkt in der
                    // Mitte des Abschnitts – bzw. auf der Mittellinie, wenn der Abschnitt von Außenwand zu Außenwand reicht
                    // und die Mittellinie darin liegt (so wie bisher ohne Löcher).
                    var hits = LineHits(allLoops, Q, nq);
                    for (int hi = 0; hi + 1 < hits.Count; hi++)
                    {
                        double s0 = hits[hi].Key, s1 = hits[hi + 1].Key;
                        if (s1 - s0 < 1e-6) continue;
                        if (!MaterialAt(cl, holeCl, Q + nq * ((s0 + s1) / 2))) continue;
                        int L0 = hits[hi].Value, L1 = hits[hi + 1].Value;
                        // Ring: nur der Abschnitt durch die Mittellinie, von der Außenwand zur Lochwand
                        bool ringIv = ring && s0 < 0 && s1 > 0 && L0 != L1;
                        if (ring && !ringIv) continue;
                        if (!ring && (L0 != 0 || L1 != 0)) continue;   // Lochwände: dort normale Kreuzrippen (SpiralLayer)
                        bool onMid = ringIv || (L0 == 0 && L1 == 0 && s0 < 0 && s1 > 0);
                        double baseS = onMid ? 0 : (s0 + s1) / 2;
                        double thP = s1 - baseS, thM = baseS - s0;   // Abstand vom Treffpunkt zu beiden Wänden
                        // "Rippen in der Mitte überlappen": Treffpunkt wechselt von Schicht zu Schicht um ± KissShift/2 %
                        // des Wandabstands zur einen bzw. anderen Seite (versetzte Fugen wie im Mauerwerk)
                        double cOff = 0;
                        if (s.KissStagger > 0.5)
                        {
                            double span = thP + thM - ww;   // lichte Weite zwischen den Wandmitten minus Wand
                            double shiftPct = Math.Max(0, Math.Min(80, s.KissShift));
                            cOff = (layerNo % 2 == 0 ? 0.5 : -0.5) * shiftPct / 100 * span;
                            // beide Rippen müssen noch über die Wand hinausragen
                            double minL = ww / 2 + w + 0.25 * w;
                            double cMax = Math.Max(0, Math.Min(thP - minL, thM - minL));
                            cOff = Math.Max(-cMax, Math.Min(cMax, cOff));
                        }
                        V2 meet = Q + nq * (baseS + cOff), meet0 = Q + nq * baseS;
                        int iid = intervalId++;
                    for (int sgn = -1; sgn <= 1; sgn += 2)
                    {
                        V2 dir = nq * sgn;   // vom Treffpunkt zur Wand
                        int li = sgn > 0 ? L1 : L0; double sEnd = sgn > 0 ? s1 : s0;
                        // Wand, an der diese Hälfte ansetzt: Außenwand (Pfad cl) oder Lochwand (Umlauf ab dem Kanal)
                        List<V2> wc = cl; double[] wS = S; double wP = P;
                        if (li == 1) { wc = hRot0; wS = hRotS0; wP = wS[wc.Count]; }
                        V2 W = Q + nq * sEnd, N = dir * -1;
                        double sW = ProjectArc(wc, wS, W);
                        V2 pw, nW; PointAt(wc, wS, sW, out pw, out nW);
                        double cosW = Math.Abs(V2.Dot(nW, N));
                        // An der Profilnase trifft die Rippe die gekrümmte Wand schräg. Erst bei sehr flachem Winkel
                        // (unter ~15°) weglassen – sonst fehlt sie dort und muss danach von der Wand neu wachsen.
                        if (cosW < 0.26) continue;
                        double hw = (w / 2) / Math.Max(cosW, 0.26);   // Fußbreite entlang der Wand, damit die Züge w auseinander liegen
                        if (li == 0) sW = Math.Max(hw + 0.02, Math.Min(wP - hw - 0.02, sW));
                        else if (sW - hw < 0.9 * w || sW + hw > wP - hEndTrim0 - 0.9 * w) continue;   // Lochumlauf: Füße nicht auf dem Kanal
                        V2 A, Bp, nn;
                        PointAt(wc, wS, sW - hw, out A, out nn);
                        PointAt(wc, wS, sW + hw, out Bp, out nn);
                        // Spitze parallel zur Mittellinie, kurz vor dem Treffpunkt: Die Gegenrippe von der anderen Wand
                        // endet genauso, die beiden Spitzen überlappen um eine halbe Rippenbreite und verschweißen
                        V2 Tq = meet + dir * (0.25 * w);
                        double dA = V2.Dot(Tq - A, N), dB = V2.Dot(Tq - Bp, N);
                        if (Math.Min(dA, dB) < ww / 2 + w) continue;   // zu kurz (Treffpunkt liegt fast an der Wand)
                        // Die Züge der Rippe dürfen keine Wand schneiden (z. B. Fuß direkt hinter einer scharfen Ecke)
                        {
                            V2 tA = A + N * dA, tB = Bp + N * dB, a0 = A + N * 0.05, b0 = Bp + N * 0.05;
                            bool cut = false;
                            foreach (var lpc in allLoops)
                                for (int e = 0, nc = lpc.Count; e < nc && !cut; e++)
                                {
                                    V2 p1 = lpc[e], p2 = lpc[(e + 1) % nc];
                                    cut = SegCross(a0, tA, p1, p2) || SegCross(b0, tB, p1, p2) || SegCross(tA, tB, p1, p2);
                                }
                            if (cut) continue;
                        }
                        double D = (dA + dB) / 2;
                        // Rippe läge längs einer Wand (Querlinie fällt genau mit einer Stirnwand zusammen, z. B. in den Ecken
                        // einer Box): ihre Mitte liegt dann praktisch auf der Wand – weglassen (hätte nie eine Stütze darunter)
                        {
                            V2 midR = (A + Bp) * 0.5 + N * (D / 2); double dm = double.MaxValue;
                            foreach (var lpc in allLoops) dm = Math.Min(dm, DistToLoop(lpc, midR));
                            if (dm < Math.Min(0.5 * (ww + w), 0.3 * D)) continue;
                        }
                        var nr = new Rib { Sa = sW - hw, Sb = sW + hw, A = A, B = Bp, M = (A + Bp) * 0.5, N = N, D = D, ExA = dA - D, ExB = dB - D, Loop = li };
                        // dieselbe Rippe ohne Versatz (Treffpunkt genau auf der Mitte) – für die Wachstumsphase
                        V2 Tq0 = meet0 + dir * (0.25 * w);
                        double dA0 = V2.Dot(Tq0 - A, N), dB0 = V2.Dot(Tq0 - Bp, N);
                        nr.D0 = (dA0 + dB0) / 2; nr.ExA0 = dA0 - nr.D0; nr.ExB0 = dB0 - nr.D0;
                        if (useLight)
                        {
                            // zwischen den Kreuzungen kürzer (Spitze bleibt parallel zur Mittellinie). Gekürzte Hälften
                            // sind ohnehin nicht verbunden -> ohne Treffpunkt-Versatz, sonst schwankte ihre Länge
                            // von Schicht zu Schicht um den Versatz. Voll lang (an der Kreuzung) bleibt der Versatz.
                            // Verbindung: ab der Kreuzung noch einige Schichten voll lang, damit sich die Hälften dort
                            // wie gewohnt überlappen (Treffpunkt wechselt von Schicht zu Schicht)
                            // Verbindungen: an jeder Kreuzung und zusätzlich n-mal gleichmäßig verteilt zwischen zwei Kreuzungen
                            int nLinks = Math.Max(0, (int)Math.Round(s.ShellMidLink));
                            double period = Sp / (nLinks + 1);
                            double dNext = Mod(cross[ti], period), dPrev = period - dNext;
                            double cap = dPrev <= connectW ? nr.D0 : lightCap(nr.D0, dNext);
                            // Aussparung nicht schlagartig öffnen (Steifigkeitssprung): nach der Verbindung genauso
                            // allmählich kürzer werden, wie die Rippe vor der nächsten Verbindung nachwächst
                            if (dPrev > connectW) cap = Math.Max(cap, Math.Min(nr.D0, nr.D0 - (dPrev - connectW) * growPerMm));
                            if (cap < nr.D0 - 1e-6)
                            {
                                nr.D = nr.D0 = cap; nr.ExA = nr.ExA0; nr.ExB = nr.ExB0;
                                // ragt kaum noch über die Wand (Mindesttiefe fast 0): Rippe an dieser Stelle weglassen
                                if (cap - ww / 2 < 0.1) nr.D = nr.D0 = 0;
                            }
                        }
                        if (nr.D > 0) { ribs.Add(nr); station[nr] = iid; }
                    }
                    }
                }
                // Ring: Rippen, die den Kanal zum Loch überlappen, entfallen (Gegenrippen kreuzen ihn direkt daneben)
                if (ring)
                    ribs.RemoveAll(rb => SegDist(rb.M, rb.Tip, chanSeg[0], chanSeg[1]) < 1.5 * w ||
                                         (rb.Loop == 0 && (rb.Sa < holeBr0.Sb + 0.9 * w || rb.Sb > P + holeBr0.Sa - 0.9 * w)));
                // je Wand nach Lage sortieren, überlappende Füße und zu dicht liegende Rippen weglassen
                var kept = new List<Rib>();
                for (int li = 0; li <= (ring ? 1 : 0); li++)
                {
                    var own = ribs.FindAll(rb => rb.Loop == li);
                    own.Sort((x, y) => x.Sa.CompareTo(y.Sa));
                    var kl = new List<Rib>();
                    foreach (var rb in own)
                    {
                        if (kl.Count > 0)
                        {
                            var pr = kl[kl.Count - 1];
                            // Füße überlappen? (Nebeneinanderliegende Rippen an einer Kreuzung haben genau eine Zugbreite
                            // Abstand – an schrägen Wänden durch Rundung knapp darunter, daher 10 % Toleranz)
                            bool clash = rb.Sa < pr.Sb + 0.9 * w || (station[pr] != station[rb] && SegDist(pr.M, pr.Tip, rb.M, rb.Tip) < 1.5 * w);
                            if (clash)
                            {
                                // Eine der beiden entfällt: die weiter von der Mitte der Form (entlang der Achse) – auf beiden
                                // Seiten gleich, so bleiben symmetrische Teile symmetrisch (vorher fiel immer die zweite in
                                // Pfadrichtung weg: auf der einen Seite die äußere, auf der anderen die innere). Kreuzen sich
                                // zwei Rippen genau auf der Mitte (Spiegelpaar), werden sie zu einer Rippe in der Mitte.
                                double tRb = V2.Dot(rb.M - g.O, u), tPr = V2.Dot(pr.M - g.O, u);
                                if (!ring && tRb * tPr < 0 && Math.Abs(Math.Abs(tRb) - Math.Abs(tPr)) < 0.05)
                                {
                                    var mr = MergeRibs(pr, rb, li == 0 ? cl : hRot0, li == 0 ? S : hRotS0);
                                    station[mr] = station[pr]; kl[kl.Count - 1] = mr;
                                }
                                else if (!ring && Math.Abs(tRb) < Math.Abs(tPr) - 1e-6) kl[kl.Count - 1] = rb;
                                continue;
                            }
                        }
                        kl.Add(rb);
                    }
                    if (li == 0 && kl.Count > 1 && (P - kl[kl.Count - 1].Sb) + kl[0].Sa < w) kl.RemoveAt(kl.Count - 1);
                    kept.AddRange(kl);
                }
                ribs = kept;
                if (cutHoles != null) CutAtHoles(ribs, cutHoles, s);
                foreach (var rb in ribs) rb.Want = rb.D;
                LimitGrowth(ribs, prevMem, maxGrow, search, startD, maxBridge);
                // Wachstumsphase: Musste eine Rippenhälfte gekürzt werden (darunter noch nicht verbunden), wächst das
                // Paar ohne Treffpunkt-Versatz genau auf die Mittellinie zu. Mit Versatz bliebe sonst dauerhaft eine
                // Lücke: Die lange Hälfte hätte jenseits der Lücke nichts unter sich, und die kurze würde in der
                // nächsten Schicht wieder auf ihren Treffpunkt zurückgenommen. Erst wenn sie sich getroffen haben,
                // wechselt der Treffpunkt wieder von Schicht zu Schicht.
                if (prevMem != null && s.KissStagger > 0.5)
                {
                    var growing = new HashSet<int>();
                    foreach (var rb in ribs) if (rb.Grown) growing.Add(station[rb]);
                    if (growing.Count > 0)
                    {
                        var redo = new List<Rib>();
                        foreach (var rb in ribs)
                            if (growing.Contains(station[rb]) && rb.D0 >= 0)
                            { rb.D = rb.D0; rb.ExA = rb.ExA0; rb.ExB = rb.ExB0; rb.Grown = false; rb.Want = rb.D; redo.Add(rb); }
                        LimitGrowth(redo, prevMem, maxGrow, search, startD, maxBridge);
                    }
                }
                if (!ring && !zoneMode) Symmetrize(ribs, cl, g.O, u);
                foreach (var rb in ribs) { ShellRibCount++; if (rb.Want - rb.D > 0.3) ShellShortCount++; }
            }
            if (zoneMode)
            {
                // Querrippen zwischen den Löchern an SpiralLayer übergeben (dort: Löcher, Augen-Rippen, Pfad).
                // Das Rippengedächtnis (ribMem) aktualisiert SpiralLayer.
                zoneOut = new ShellZone { U = u, O = g.O };
                zoneOut.Iv.AddRange(zoneT);
                foreach (var rb in ribs) if (rb.D > 0) zoneOut.Ribs.Add(rb);
                return null;
            }
            foreach (var rb in ribs) if (rb.D > 0) ribNew.Add(new RibMem { M = rb.M, N = rb.N, D = rb.D });
            ribMem.Clear(); ribMem.AddRange(ribNew);
            var plain = new List<Rib>();
            foreach (var rb in ribs) if (rb.D > 0 && rb.Loop == 0) plain.Add(rb);
            var shellBr = new List<Bridge>();
            int phTotal = 0;
            if (ring)
            {
                // Lochumlauf mit den Rippenhälften der Lochwand als Abstecher von der Außenwand (durch den Kanal)
                var own = new List<Rib>();
                foreach (var rb in ribs) if (rb.D > 0 && rb.Loop == 1) own.Add(rb);
                holeBr0.Inner = EmitRibs(hRot0, own, null, hEndTrim0, s, out phTotal);
                plain.RemoveAll(rb => rb.Sb > holeBr0.Sa - w && rb.Sa < holeBr0.Sb + w);
                shellBr.Add(holeBr0);
            }
            AddIslandBridges(plain, shellBr, extra, w);
            var st = EmitRibs(cl, plain, shellBr.Count > 0 ? shellBr : null, 0, s, out placed);
            placed += phTotal;
            return st;
        }

        /// <summary>Option „Löcher nur aussparen“: Rippen so weit kürzen, dass ihr Material (± eine Zugbreite um die
        /// Mittellinie der Rippe, Spitze eine halbe darüber hinaus) nicht in ein Loch ragt. Die Rippenenden bilden
        /// dann den Rand der Aussparung. Rippen, die dabei nicht mehr über die Wand ragen, entfallen.</summary>
        static void CutAtHoles(List<Rib> ribs, List<List<V2>> holes, Settings s)
        {
            double w = s.RibW, clear = w + 0.05, minD = s.LineW / 2 + w;
            // Lochkonturen mit Begrenzungsrahmen (schnelle Vorprüfung)
            var box = new List<double[]>();
            foreach (var h in holes)
            {
                double x0 = double.MaxValue, y0 = double.MaxValue, x1 = double.MinValue, y1 = double.MinValue;
                foreach (var p in h) { x0 = Math.Min(x0, p.X); y0 = Math.Min(y0, p.Y); x1 = Math.Max(x1, p.X); y1 = Math.Max(y1, p.Y); }
                box.Add(new[] { x0 - clear, y0 - clear, x1 + clear, y1 + clear });
            }
            Func<V2, V2, double> dist = (a, b) =>
            {
                double d = double.MaxValue;
                for (int k = 0; k < holes.Count; k++)
                {
                    var bx = box[k];
                    if (Math.Max(a.X, b.X) < bx[0] || Math.Min(a.X, b.X) > bx[2] || Math.Max(a.Y, b.Y) < bx[1] || Math.Min(a.Y, b.Y) > bx[3]) continue;
                    var h = holes[k];
                    for (int i = 0; i < h.Count; i++) d = Math.Min(d, SegDist(a, b, h[i], h[(i + 1) % h.Count]));
                }
                return d;
            };
            foreach (var rb in ribs)
            {
                if (rb.D <= 0) continue;
                // längste Variante dieser Rippe (mit Spitzen-Zuschlag bzw. ohne Treffpunkt-Versatz)
                double full = rb.D + Math.Max(0, Math.Max(rb.ExA, rb.ExB));
                if (rb.D0 >= 0) full = Math.Max(full, rb.D0 + Math.Max(0, Math.Max(rb.ExA0, rb.ExB0)));
                if (dist(rb.M, rb.M + rb.N * full) >= clear) continue;
                double lo = 0, hi = full;
                if (dist(rb.M, rb.M + rb.N * 0.01) < clear) lo = -1;   // sitzt schon am Fuß im Loch
                else for (int it = 0; it < 16; it++) { double mid = (lo + hi) / 2; if (dist(rb.M, rb.M + rb.N * mid) >= clear) lo = mid; else hi = mid; }
                if (lo < minD) { rb.D = 0; continue; }
                if (rb.D + Math.Max(0, Math.Max(rb.ExA, rb.ExB)) > lo) { rb.D = Math.Min(rb.D, lo); rb.ExA = rb.ExB = 0; rb.Kiss = false; rb.Span = false; }
                if (rb.D0 >= 0 && rb.D0 + Math.Max(0, Math.Max(rb.ExA0, rb.ExB0)) > lo) { rb.D0 = Math.Min(rb.D0, lo); rb.ExA0 = rb.ExB0 = 0; }
            }
            ribs.RemoveAll(rb => rb.D <= 0);
        }

        /// <summary>Schalenmodus, symmetrische Schicht:Ist die Kontur spiegelbildlich zur Ebene durch O senkrecht zur Achse u,
        /// werden auch die Rippen spiegelbildlich gemacht. Das Muster selbst ist schon symmetrisch; Unterschiede entstehen
        /// nur an Sonderstellen (Spiralstart an einem Ende, Brücken zu weiteren Teilen, Stütze darunter). Zu jeder Rippe wird
        /// der Spiegelpartner gesucht: Sind beide da, bekommen beide die kürzere Länge (kürzer ist immer gestützt); ohne
        /// Partner entfällt die Rippe.</summary>
        static void Symmetrize(List<Rib> ribs, List<V2> cl, V2 O, V2 u)
        {
            Func<V2, V2> mir = p => p - u * (2 * V2.Dot(p - O, u));
            int bad = 0, cnt = 0, stepI = Math.Max(1, cl.Count / 300);
            for (int i = 0; i < cl.Count; i += stepI) { cnt++; if (DistToLoop(cl, mir(cl[i])) > 0.1) bad++; }
            if (cnt < 8 || bad > cnt / 50) return;   // Kontur nicht spiegelbildlich: nichts tun
            var live = ribs.FindAll(r => r.D > 0);
            foreach (var r in live)
            {
                if (r.D <= 0) continue;
                V2 mm = mir(r.M), mn = r.N - u * (2 * V2.Dot(r.N, u));
                Rib best = null; double bd = 0.35;
                foreach (var q in live)
                {
                    if (q.D <= 0) continue;
                    double d = V2.Dist(q.M, mm);
                    if (d < bd && V2.Dot(q.N, mn) > 0.95) { bd = d; best = q; }
                }
                if (best == null) { r.D = 0; continue; }
                if (best == r) continue;
                double dm = Math.Min(r.D, best.D); r.D = dm; best.D = dm;
            }
        }

        /// <summary>Zwei sich überlappende Querrippen (Spiegelpaar an der Symmetrieebene) zu einer Rippe dazwischen zusammenlegen</summary>
        static Rib MergeRibs(Rib a, Rib b, List<V2> c, double[] S)
        {
            double sa = (a.Sa + b.Sa) / 2, sb = (a.Sb + b.Sb) / 2;
            V2 A, B, nn; PointAt(c, S, sa, out A, out nn); PointAt(c, S, sb, out B, out nn);
            return new Rib
            {
                Sa = sa, Sb = sb, A = A, B = B, M = (A + B) * 0.5, N = (a.N + b.N).Norm(), Loop = a.Loop,
                D = (a.D + b.D) / 2, ExA = (a.ExA + b.ExA) / 2, ExB = (a.ExB + b.ExB) / 2,
                D0 = (a.D0 + b.D0) / 2, ExA0 = (a.ExA0 + b.ExA0) / 2, ExB0 = (a.ExB0 + b.ExB0) / 2
            };
        }

        static Stroke ClosedStroke(List<V2> p, byte kind)
        {
            var s = new Stroke();
            foreach (var q in p) s.Pts.Add(new PP(q, kind));
            s.Pts.Add(new PP(p[0], kind));
            return s;
        }

        /// <summary>Schnitt einer Füllreihe mit dem Rand: x, welcher Randring, Bogenlänge darauf</summary>
        struct FillHit { public double X, S; public int Loop; }

        /// <summary>Weg am Rand (Randring) von einem Linienende zum Anfang der nächsten Linie. Nur Zwischenpunkte;
        /// null, wenn die beiden auf verschiedenen Ringen liegen, der Weg den Streifen zwischen den beiden Reihen
        /// verlässt oder länger als maxLen ist.</summary>
        static List<V2> RimLink(List<List<V2>> rl, List<double[]> rS, FillHit a, FillHit b, double ylo, double yhi, double maxLen)
        {
            if (a.Loop != b.Loop || double.IsNaN(ylo)) return null;
            var r = rl[a.Loop]; var S = rS[a.Loop]; int n = r.Count; double P = S[n];
            List<V2> best = null; double bestLen = double.MaxValue;
            for (int dir = -1; dir <= 1; dir += 2)
            {
                double len = dir > 0 ? Mod(b.S - a.S, P) : Mod(a.S - b.S, P);
                if (len > maxLen || len >= bestLen) continue;
                var pts = new List<V2>(); bool ok = true;
                // Randpunkte zwischen a und b in Laufrichtung: erster Punkt hinter a, dann weiter bis b
                int start = 0;
                if (dir > 0) { while (start < n && S[start] <= a.S + 1e-9) start++; start %= n; }
                else { start = n - 1; while (start >= 0 && S[start] >= a.S - 1e-9) start--; if (start < 0) start = n - 1; }
                for (int k = 0, idx = start; k < n; k++, idx = (idx + dir + n) % n)
                {
                    double d = dir > 0 ? Mod(S[idx] - a.S, P) : Mod(a.S - S[idx], P);
                    if (d >= len - 1e-9) break;
                    if (r[idx].Y < ylo - 1e-6 || r[idx].Y > yhi + 1e-6) { ok = false; break; }   // verlässt den Streifen
                    pts.Add(r[idx]);
                }
                if (ok) { best = pts; bestLen = len; }
            }
            return best;
        }

        // ---------------- Boden-Füllung (Linien)
        static List<Stroke> Infill(List<List<V2>> region, double w, double angleDeg, V2? from = null)
        {
            var res = new List<Stroke>();
            double a = angleDeg * Math.PI / 180, ca = Math.Cos(a), sa = Math.Sin(a);
            var rl = new List<List<V2>>();
            double minY = double.MaxValue, maxY = double.MinValue;
            foreach (var lp in region)
            {
                // Außenkontur (CCW) nach innen, Löcher (CW) ins Material versetzen
                var b = Offset(lp, w / 2 + w * 0.85);
                var r = new List<V2>();
                foreach (var q in b) { var rq = new V2(q.X * ca + q.Y * sa, -q.X * sa + q.Y * ca); r.Add(rq); minY = Math.Min(minY, rq.Y); maxY = Math.Max(maxY, rq.Y); }
                rl.Add(r);
            }
            // Zickzack wie in Orca/Prusa: Die Linien werden nicht einzeln gedruckt (Sprung nach jeder Linie,
            // bei einem Rohr jedes Mal quer über das Loch), sondern zu Bahnen verbunden: Das Ende einer Linie
            // geht am Rand entlang direkt in die benachbarte Linie der nächsten Reihe über. Eine neue Bahn
            // (mit Leerfahrt) beginnt nur, wo sich die Fläche teilt oder wieder zusammenläuft (z. B. am Loch).
            var chains = new List<List<V2>>();          // fertige Bahnen (im gedrehten System)
            var open = new List<List<V2>>();            // Bahnen, die in der letzten Reihe weitergeführt wurden
            var openSeg = new List<FillHit[]>();        // deren letzte Linie {links, rechts}
            double maxLink = 10 * w;                    // längste Verbindung am Rand entlang (sonst neue Bahn)
            var rS = new List<double[]>();              // Bogenlänge je Randpunkt
            foreach (var r in rl) rS.Add(ArcLengths(r));
            double yPrev = double.NaN;
            for (double y = minY + w / 2; y < maxY; y += w)
            {
                var xs = new List<FillHit>();
                for (int li = 0; li < rl.Count; li++)
                {
                    var r = rl[li];
                    for (int i = 0, j = r.Count - 1; i < r.Count; j = i++)
                    {
                        V2 p = r[j], q = r[i];
                        if ((p.Y <= y && q.Y > y) || (q.Y <= y && p.Y > y))
                        {
                            double f = (y - p.Y) / (q.Y - p.Y);
                            // Bogenlänge an der Schnittstelle (Kante j -> i; die letzte Kante schließt den Ring)
                            double sj = rS[li][j], seg = V2.Dist(p, q);
                            xs.Add(new FillHit { X = p.X + f * (q.X - p.X), Loop = li, S = sj + f * seg });
                        }
                    }
                }
                xs.Sort((m1, m2) => m1.X.CompareTo(m2.X));
                var segs = new List<FillHit[]>();
                for (int i = 0; i + 1 < xs.Count; i += 2) if (xs[i + 1].X - xs[i].X > w) segs.Add(new[] { xs[i], xs[i + 1] });
                var nOpen = new List<List<V2>>(); var nSeg = new List<FillHit[]>();
                var used = new bool[open.Count];
                foreach (var sg in segs)
                {
                    // Bahn aus der Reihe davor, deren Linie diese überlappt
                    List<V2> ch = null;
                    for (int c = 0; c < open.Count && ch == null; c++)
                    {
                        if (used[c] || !(openSeg[c][0].X < sg[1].X && openSeg[c][1].X > sg[0].X)) continue;
                        var prev = open[c]; V2 e = prev[prev.Count - 1];
                        // weiter auf der Seite, an der die vorherige Linie endete – am Rand entlang dorthin
                        bool right = e.X > (openSeg[c][0].X + openSeg[c][1].X) / 2;
                        FillHit fromH = right ? openSeg[c][1] : openSeg[c][0], to = right ? sg[1] : sg[0];
                        var link = RimLink(rl, rS, fromH, to, Math.Min(yPrev, y), Math.Max(yPrev, y), maxLink);
                        if (link == null) continue;
                        used[c] = true; ch = prev;
                        ch.AddRange(link);
                        ch.Add(new V2(to.X, y)); ch.Add(new V2(right ? sg[0].X : sg[1].X, y));
                    }
                    if (ch == null) { ch = new List<V2> { new V2(sg[0].X, y), new V2(sg[1].X, y) }; chains.Add(ch); }
                    nOpen.Add(ch); nSeg.Add(sg);
                }
                open = nOpen; openSeg = nSeg; yPrev = y;
            }
            // Bahnen nacheinander: jeweils die, deren Anfang oder Ende am nächsten liegt (ggf. umgedreht)
            var left = new List<List<V2>>(chains);
            // Anfang: nahe beim Ende der zuletzt gedruckten Wand (im gedrehten System)
            V2 cur = from.HasValue ? new V2(from.Value.X * ca + from.Value.Y * sa, -from.Value.X * sa + from.Value.Y * ca)
                                   : (left.Count > 0 ? left[0][0] : new V2());
            while (left.Count > 0)
            {
                int bi = 0; bool rev = false; double bd = double.MaxValue;
                for (int c = 0; c < left.Count; c++)
                {
                    double d0 = V2.Dist(cur, left[c][0]), d1 = V2.Dist(cur, left[c][left[c].Count - 1]);
                    if (d0 < bd) { bd = d0; bi = c; rev = false; }
                    if (d1 < bd) { bd = d1; bi = c; rev = true; }
                }
                var ch = left[bi]; left.RemoveAt(bi);
                if (rev) ch.Reverse();
                var st = new Stroke();
                foreach (var q in ch) st.Pts.Add(new PP(q.X * ca - q.Y * sa, q.X * sa + q.Y * ca, 2));
                res.Add(st);
                cur = ch[ch.Count - 1];
            }
            return res;
        }

        // ---------------- Spiralschicht mit Kreuzrippen
        /// <param name="c">Wand-Mittellinie (Material liegt links)</param>
        /// <param name="region">Konturen des Materials: [0] außen, danach Löcher</param>
        /// <param name="isHole">Wand eines Lochs: Rippen nur, wenn die Gegenwand außer Reichweite ist</param>
        /// <param name="endTrim">Pfad endet um diese Länge vor dem Startpunkt (Rückweg des Durchbruchs)</param>
        /// <param name="bridges">Durchbrüche zu Löchern, die in den Pfad eingefügt werden</param>
        static List<Rib> PlanRibs(List<V2> c, List<List<V2>> region, double z, int nf, Settings s,
                                  bool isHole, double endTrim, List<double> bridgeS, V2 refPt, List<double> fixedPos = null,
                                  List<V2> pairPrev = null, List<V2> pairOut = null, bool keepInRange = false, double phase = double.NaN, double phaseB = double.NaN,
                                  int selfLoop = -1, bool spansOnly = false)
        {
            if (bridgeS == null) bridgeS = new List<double>();
            double wb = 2 * s.RibW;
            double w = s.RibW;          // Breite je Rippenzug (Rippe = 2 Züge)
            double ww = s.LineW;        // Wandstärke
            // Mindesttiefe (ab Wandmitte): Rippe ragt mindestens eine Rippenbreite über die Wand-Innenseite
            double minD = ww / 2 + w;
            // Spitze muss so weit von der Außenkontur weg sein: Gegenwand (ww) + halbe Spitze + Spalt
            double needWall = ww + w;
            bool cornerCross = s.CornerCross > 0.5;   // Rippen in Ecken über die Winkelhalbierende bis zur Berührung
            int n = c.Count;
            var S = new double[n + 1];
            for (int i = 0; i < n; i++) S[i + 1] = S[i] + V2.Dist(c[i], c[(i + 1) % n]);
            double P = S[n];

            var pos = new List<double>();
            if (fixedPos != null)
            {
                // vorgegebene Lagen (z. B. auf die Lochwand projiziertes Außenmuster)
                if (s.RibDepth >= minD) foreach (var fp in fixedPos) pos.Add(Mod(fp, P));
                pos.Sort();
            }
            else if (s.RibDepth >= minD && nf > 0)
            {
                // Bezug: fester Punkt in der Ebene, nicht der (wandernde) Startpunkt des Pfads
                double sRef = ProjectArc(c, S, refPt);
                // Wanderung: als aufsummierter Anteil am Umfang (gleicher Winkel auch bei Konus) oder alt: Höhe x tan
                double shift = double.IsNaN(phase) ? z * Math.Tan(s.RibAngle * Math.PI / 180) : phase * P;
                double shiftB = double.IsNaN(phaseB) ? shift : phaseB * P;   // Gegenrichtung (eigene Phase nach Rippenwechsel)
                for (int j = 0; j < nf; j++)
                {
                    pos.Add(Mod(sRef + j * P / nf + shift, P));
                    pos.Add(Mod(sRef + (j + 0.5) * P / nf - shiftB, P));
                }
                pos.Sort();
            }
            // Rippen, die über den Spiral-Startpunkt laufen, minimal verschieben statt weglassen
            double edge = w / 2 + 0.02;
            double Pe = P - endTrim;
            for (int i = 0; i < pos.Count; i++)
            {
                if (pos[i] < edge) pos[i] = edge;
                else if (pos[i] > P - edge) pos[i] = P - edge;
            }
            // Bereich des Rückwegs (Loch) und der Durchbrüche (Außenwand) freihalten
            pos.RemoveAll(p => p > Pe - edge - (endTrim > 0 ? w : 0));
            if (endTrim > 0) pos.RemoveAll(p => p < 2.5 * w);   // Platz für den Hinweg der Verbindung
            foreach (var bs0 in bridgeS) { double bs = bs0; pos.RemoveAll(p => Math.Abs(p - bs) < wb / 2 + 1.5 * w); }
            pos.Sort();
            // Kreuzungen: Rippen mit >= 2 Rippenbreiten Abstand werden beide gedruckt (liegen dann direkt
            // aneinander). Kommen sie sich näher, werden sie zu einer Rippe in ihrer Mitte zusammengelegt,
            // die beide Linien überdeckt – so entsteht am Kreuzungspunkt keine Lücke.
            var ribs = new List<double>();
            foreach (var p in pos)
            {
                int last = ribs.Count - 1;
                if (last >= 0 && p - ribs[last] < 2 * w) ribs[last] = (ribs[last] + p) / 2;
                else ribs.Add(p);
            }
            // Abstand über die Naht hinweg prüfen
            if (endTrim <= 0 && ribs.Count > 1 && (P - ribs[ribs.Count - 1]) + ribs[0] < 2 * w)
            {
                double mid = (ribs[ribs.Count - 1] - P + ribs[0]) / 2;
                ribs.RemoveAt(ribs.Count - 1);
                ribs[0] = Math.Max(edge, mid);
            }

            // Ecken (Knick > 30°) mit nach innen zeigender Winkelhalbierender
            var cornerV = new List<V2>(); var cornerB = new List<V2>();
            for (int i = 0; i < n; i++)
            {
                // Nachbarn mit Mindestabstand suchen (fast doppelte Punkte, z. B. am Spiralstart, ignorieren)
                V2 v = c[i], a = v, b = v;
                for (int k = 1; k < n; k++) { a = c[(i - k + n) % n]; if (V2.Dist(a, v) >= 0.3) break; }
                for (int k = 1; k < n; k++) { b = c[(i + k) % n]; if (V2.Dist(b, v) >= 0.3) break; }
                if (V2.Dist(a, v) < 1e-6 || V2.Dist(b, v) < 1e-6) continue;
                V2 d1 = (v - a).Norm(), d2 = (b - v).Norm();
                if (V2.Dot(d1, d2) > Math.Cos(30 * Math.PI / 180)) continue;
                V2 bis = (v - a).LeftNormal() + (b - v).LeftNormal();
                if (bis.Len < 1e-6) bis = (v - a).LeftNormal();
                cornerV.Add(v); cornerB.Add(bis.Norm());
            }

            // 1) Kandidaten: Lage, Richtung und maximale Tiefe (Abstand zur Wand)
            var cand = new List<Rib>();
            double lastSb = -1;
            foreach (double sr in ribs)
            {
                double sa = sr - w / 2, sb = sr + w / 2;
                if (sa < lastSb + w - 1e-6) continue; // überlappt mit vorheriger Rippe
                V2 A, Bp, nA, nB, mp, nrm;
                PointAt(c, S, sa, out A, out nA);
                PointAt(c, S, sb, out Bp, out nB);
                PointAt(c, S, sr, out mp, out nrm);
                double D = s.RibDepth;
                bool ok = false, span = false, kiss = false;
                // Liegt die Wand eines Lochs (bzw. vom Loch aus die Gegenwand) in Reichweite?
                int hitLoop;
                double tHit = RayHit(region, (A + Bp) * 0.5, nrm, 0.05, out hitLoop);
                double reach = tHit - ww / 2;               // bis zur Mitte der Gegenwand
                // Treffpunkt in der Mitte: Spitzen ragen je w/2 über ihren Endpunkt -> Berührung bei
                // D_außen + D_innen = reach - w; dazu 0,3 w Überlappung zum Verschweißen.
                // Treffpunkt wechselt von Schicht zu Schicht nach außen/innen (wie versetzte Fugen im
                // Mauerwerk), damit die Nahtstellen übereinander nicht in einer Linie liegen.
                int layerNo = (int)Math.Round(z / Math.Max(0.01, s.LayerH));
                double shiftPct = s.KissStagger > 0.5 ? Math.Max(0, Math.Min(80, s.KissShift)) : 0; // aus = Mittellinie
                // Paar-Grenze mit Hysterese: Ein Paar entsteht bei Abstand <= 2 x Rippentiefe, trennt sich aber
                // erst bei 2 x Rippentiefe + hyst, wenn die Rippe darunter (gleiche Stelle, eine Schicht tiefer)
                // schon ein Paar war -> an der Grenze kein Hin- und Herspringen von Schicht zu Schicht.
                double pairLim = 2 * s.RibDepth, hyst = Math.Max(1.0, 0.2 * s.RibDepth);
                bool wasPair = false;
                if (pairPrev != null && hitLoop > 0)
                {
                    double tolP = 1.5 * w + s.LayerH * Math.Tan(s.RibAngle * Math.PI / 180) + 0.05;
                    foreach (var pm in pairPrev) if (V2.Dist(pm, mp) <= tolP) { wasPair = true; break; }
                }
                double lim = pairLim + (wasPair ? hyst : 0);
                // Übergangszone vor der Grenze: Treffpunkt-Versatz gleitend auf die Mittellinie zurücknehmen,
                // damit die Rippenlängen dort nicht abwechselnd über die Rippentiefe hinaus springen
                double zone = Math.Max(1.5, 0.3 * s.RibDepth);
                shiftPct *= Math.Max(0, Math.Min(1, (pairLim - (reach - w)) / zone));
                double f = 0.5 + (layerNo % 2 == 0 ? 0.5 : -0.5) * shiftPct / 100;
                double kissD = f * (reach - w) + 0.15 * w;           // Außenrippe
                double kissDi = (1 - f) * (reach - w) + 0.15 * w;    // Gegenrippe innen
                if (kissD < minD || kissDi < minD) { kissD = kissDi = (reach - w) / 2 + 0.15 * w; } // zu eng: mittig
                bool noInner = s.InnerRibs < 0.5;            // Lochwand ohne eigene Rippen
                bool inRange = hitLoop >= 0 && (reach - w <= lim || (noInner && hitLoop > 0));
                // Lochwand -> anderes Loch in Reichweite: ein Steg von Loch zu Loch (nur vom Loch mit der kleineren
                // Nummer aus, sonst lägen zwei Stege übereinander). Lochwand -> Außenwand: dort kommen die Gegenrippen.
                bool holeToHole = isHole && inRange && selfLoop > 0 && hitLoop > selfLoop;
                if (inRange && isHole && !keepInRange && !holeToHole) continue;   // Gegenrippen kommen von der Außenwand
                if (spansOnly && !holeToHole) continue;
                if (inRange && hitLoop > 0)
                {
                    if (pairOut != null) pairOut.Add(mp);
                    span = true; ok = true;
                    if (holeToHole) D = reach;                     // Steg reicht bis in die Wand des anderen Lochs
                    else if (noInner) D = reach;                       // Außenrippe reicht allein bis in die Lochwand
                    else if (kissD >= minD) { kiss = true; D = kissD; } // Außen- und Innenrippe treffen sich
                    else D = reach;                                // zu eng: eine Rippe überspannt ganz
                }
                if (!span)
                {
                    while (D >= minD)
                    {
                        if (RibOk(region, A, Bp, A + nrm * D, Bp + nrm * D, needWall)) { ok = true; break; }
                        D *= 0.85;
                    }
                    // genauer: größte zulässige Tiefe zwischen D und dem letzten zu langen Versuch suchen
                    if (ok && D < s.RibDepth - 1e-6)
                    {
                        double lo = D, hiD = Math.Min(s.RibDepth, D / 0.85);
                        for (int it = 0; it < 8; it++) { double mid = (lo + hiD) / 2; if (RibOk(region, A, Bp, A + nrm * mid, Bp + nrm * mid, needWall)) lo = mid; else hiD = mid; }
                        D = lo;
                    }
                }
                if (!ok) continue;
                // Rippe darf nicht über die Winkelhalbierende einer Ecke hinausragen –
                // nur um 'weld' darüber, damit sich Rippen beider Seiten dort verschweißen.
                double weld = 0.25 * w;
                V2 M = (A + Bp) * 0.5, T = (Bp - A).Norm();
                var rib = new Rib { Sa = sa, Sb = sb, A = A, B = Bp, N = nrm, M = M };
                for (int ci = 0; ci < cornerV.Count; ci++)
                {
                    V2 V = cornerV[ci], bis = cornerB[ci];
                    if (V2.Dist(V, M) > D + 3 * w) continue;            // Ecke zu weit weg
                    Func<V2, double> side = q => bis.X * q.Y - bis.Y * q.X; // vorzeichenbehafteter Abstand zur Halbierenden
                    double a0 = side(M - V);
                    int sgn = a0 >= 0 ? 1 : -1;
                    a0 *= sgn;
                    rib.Corners.Add(ci); rib.Sides.Add(sgn);
                    double rate = sgn * side(nrm);                       // Annäherung je mm Tiefe
                    double half = Math.Abs(side(T)) * w;                 // halbe Rippenbreite quer zur Halbierenden
                    if (a0 - half < 0) { D = 0; break; }                 // Rippe sitzt direkt in der Ecke
                    if (rate >= 0) continue;                             // läuft von der Halbierenden weg
                    double tMax = (a0 - half + weld) / -rate - w / 2;    // w/2: Überstand der Spitze
                    // Über die Halbierende hinaus darf die Rippe gerade weiterlaufen, solange sie die Nachbarwand
                    // nicht überdeckt (RibOk oben) – unten wird sie dann bis zur Berührung der Rippen der anderen
                    // Wand gekürzt, so verschweißen die Rippen in der Ecke miteinander.
                    if (tMax < D && !(cornerCross && !span)) { D = tMax; rib.CornerLimited = true; }
                }
                if (D < minD) continue;
                rib.D = D;
                double planned = kiss ? kissD : reach;
                rib.Span = span && D >= planned - 1e-6;
                rib.Kiss = kiss && rib.Span;
                rib.Hit = M + nrm * tHit; rib.HitLoop = hitLoop; rib.RayT = tHit;
                if (rib.Kiss) { rib.Reach = reach; rib.InnerD = kissDi; rib.KissLong = Math.Max(kissD, kissDi); }
                cand.Add(rib);
                lastSb = sb;
            }

            // 2) Rippen, die sich kreuzen würden (z. B. an Außenecken): die längere wird genau so weit
            //    gekürzt, dass ihre Spitze seitlich an der anderen anliegt -> beide stützen sich und
            //    verschweißen (leichte Überlappung von ~0,2 Linienbreiten).
            //    Eine Rippe ist 2 Linien breit (Hin- und Rückweg), Kante = Mittellinie ± w;
            //    die Spitze ragt w/2 über ihren Endpunkt hinaus -> Berührung bei 1,5 w, Ziel 1,3 w.
            double touch = 1.3 * w;
            for (int iter = 0; iter < 8; iter++)
            {
                bool changed = false;
                for (int i = 0; i < cand.Count; i++)
                {
                    var ri = cand[i]; if (ri.D <= 0) continue;
                    for (int j = 0; j < cand.Count; j++)
                    {
                        if (j == i) continue;
                        var rj = cand[j]; if (rj.D <= 0) continue;
                        if (V2.Dist(ri.M, rj.M) > ri.D + rj.D + 2 * w) continue; // zu weit weg
                        if (!cornerCross && OppositeOfBisector(ri, rj)) continue; // treffen sich an der Halbierenden -> verschweißen erlaubt
                        // nur Rippen, deren Spitze in die andere hineinläuft (nicht parallele Nachbarn)
                        if (SegDist(ri.M, ri.Tip, rj.M, rj.Tip) >= touch) continue;
                        if (ri.Span && rj.Span) continue;     // verbindende Stege nie kürzen
                        var lng = ri.D >= rj.D ? ri : rj;
                        if (lng.Span) lng = ReferenceEquals(lng, ri) ? rj : ri;
                        var oth = ReferenceEquals(lng, ri) ? rj : ri;
                        // größte Tiefe suchen, bei der die Spitze die andere Rippe gerade berührt
                        double lo = 0, hi = lng.D;
                        for (int k = 0; k < 14; k++)
                        {
                            double mid = (lo + hi) / 2;
                            if (SegDist(lng.M, lng.M + lng.N * mid, oth.M, oth.Tip) >= touch) lo = mid; else hi = mid;
                        }
                        lng.D = lo >= minD ? lo : 0;
                        changed = true;
                        if (ri.D <= 0) break;
                    }
                }
                if (!changed) break;
            }

            var outList = new List<Rib>();
            foreach (var rb in cand) if (rb.D > 0) outList.Add(rb);
            return outList;
        }

        /// <summary>Pfad erzeugen: Rippe setzt mittig in der Wand an (harter Knick, normaler Fluss).
        /// Durchbrüche werden wie Rippen eingefügt, statt einer Spitze wird das Loch umrundet.</summary>
        static Stroke EmitRibs(List<V2> c, List<Rib> ribs, List<Bridge> bridges, double endTrim, Settings s, out int placed)
        {
            placed = 0;
            double wb = 2 * s.RibW;
            int n = c.Count;
            var S = ArcLengths(c);
            double Pe = S[n] - endTrim;
            var items = new List<Rib>(ribs);
            if (bridges != null)
                foreach (var br in bridges) items.Add(new Rib { Sa = br.Sa, Sb = br.Sb, A = br.A, B = br.B, Br = br });
            items.Sort((x, y) => x.Sa.CompareTo(y.Sa));
            // Höhe (F = Anteil der Schichthöhe) hängt nur von der Lage entlang DIESER Wand ab:
            // jede Wand steigt über ihren eigenen Umfang um genau eine Schichthöhe; Rippen liegen auf
            // der Höhe ihres Ansatzpunkts -> an jeder Stelle jeder Wand exakt die eingestellte Schichthöhe.
            double Pf = S[n];
            Func<double, double> F = sv => Math.Max(0, Math.Min(1, sv / Pf));
            var st = new Stroke();
            int vi = 0;
            foreach (var rb in items)
            {
                while (vi < n && S[vi] < rb.Sa) { st.Pts.Add(new PP(c[vi], 0, F(S[vi]))); vi++; }
                double fa = F(rb.Sa), fb = F(rb.Sb);
                st.Pts.Add(new PP(rb.A, 0, fa));
                if (rb.Br != null)
                {
                    // Loch: eigene Rampe über seinen Umfang, beginnend auf der Höhe des Abzweigs
                    // (Abstecher markiert: Höhenausgleich zur Schicht darunter, Auslaufrunde)
                    var ip = rb.Br.Inner.Pts;
                    var p0 = new PP(new V2(ip[0].X, ip[0].Y), rb.Br.Kind, fa + Math.Max(0, ip[0].F)); p0.Det = true;
                    st.Pts.Add(p0);                                                            // Hinweg zum Loch / Teil
                    for (int i = 1; i < ip.Count; i++)
                    {
                        var q = ip[i]; q.F = fa + Math.Max(0, q.F); q.Det = true; st.Pts.Add(q);   // Loch / Teil umrunden
                    }
                    st.Pts.Add(new PP(rb.B, rb.Br.Kind, fb));                                // Rückweg zur Außenwand
                }
                else
                {
                    st.Pts.Add(new PP(rb.A + rb.N * Math.Max(0, rb.D + rb.ExA), 1, fa));
                    st.Pts.Add(new PP(rb.B + rb.N * Math.Max(0, rb.D + rb.ExB), 1, fb));
                    st.Pts.Add(new PP(rb.B, 1, fb));
                    placed++;
                }
                while (vi < n && S[vi] <= rb.Sb) vi++;
            }
            if (endTrim > 0)
            {
                while (vi < n && S[vi] < Pe) { st.Pts.Add(new PP(c[vi], 0, F(S[vi]))); vi++; }
                V2 pe, nn; PointAt(c, S, Pe, out pe, out nn);
                st.Pts.Add(new PP(pe, 0, F(Pe)));
                return st;
            }
            while (vi < n) { st.Pts.Add(new PP(c[vi], 0, F(S[vi]))); vi++; }
            st.Pts.Add(new PP(c[0], 0, 1.0));
            return st;
        }

        class Rib
        {
            public double Sa, Sb, D;
            public V2 A, B, N, M;
            public bool Span;      // reicht bis zur Lochwand bzw. bis zur Mitte (nicht kürzen)
            public bool Kiss;      // trifft mittig auf eine Gegenrippe der Lochwand
            public V2 Hit;         // Treffpunkt des Strahls auf der Lochkontur
            public int HitLoop;    // Index der getroffenen Lochkontur in der Region
            public Bridge Br;      // Verbindungsrippe: läuft bis ins Loch durch
            public bool Used;      // schon als Verbindung vergeben
            public double Reach;   // Abstand bis zur Mitte der Gegenwand (für Kiss-Rippen)
            public double InnerD;  // Länge der zugehörigen Gegenrippe auf der Lochwand
            public double RayT = double.MaxValue; // Abstand bis zur nächsten Kontur in Rippenrichtung
            public bool Forced;    // Gegenrippe auf der Lochwand
            public bool Grown;     // durch die Überhang-Begrenzung gekürzt
            public bool CornerLimited; // Länge durch die Winkelhalbierende einer Ecke begrenzt
            public bool Welded;    // Beinahe-Treffer: bis zur gegenüberliegenden Lochrippe verlängert
            public bool Shell;     // Querrippe des Schalenmodus zwischen den Löchern (Länge schon begrenzt)
            public double KissLong; // längere der beiden Treffpunkt-Varianten (für die Wachstumsphase)
            public double ExA, ExB; // Schalenmodus: Zuschlag zur Tiefe je Zug (Spitze parallel zum Mittelsteg)
            public double D0 = -1, ExA0, ExB0; // Schalenmodus: Länge ohne Treffpunkt-Versatz (Treffpunkt genau auf der Mittellinie)
            public double Want;     // Schalenmodus: gewünschte Länge vor der Überhang-Begrenzung (für die Auswertung)
            public int Loop;        // Schalenmodus: Wand, an der die Rippe ansetzt (0 = außen, 1.. = Loch)
            public List<Rib> Partners = new List<Rib>(); // Außenrippen, die auf diese Gegenrippe treffen
            public int ConnHole;   // Index des verbundenen Lochs
            public List<int> Corners = new List<int>(), Sides = new List<int>(); // nahe Ecken und Seite der Halbierenden
            public V2 Tip { get { return M + N * D; } }
        }

        static bool OppositeOfBisector(Rib a, Rib b)
        {
            for (int i = 0; i < a.Corners.Count; i++)
            {
                int k = b.Corners.IndexOf(a.Corners[i]);
                if (k >= 0 && b.Sides[k] != a.Sides[i]) return true;
            }
            return false;
        }

        static double SegDist(V2 p1, V2 p2, V2 q1, V2 q2)
        {
            if (SegCross(p1, p2, q1, q2)) return 0;
            return Math.Min(Math.Min(PointLineDist(p1, q1, q2), PointLineDist(p2, q1, q2)),
                            Math.Min(PointLineDist(q1, p1, p2), PointLineDist(q2, p1, p2)));
        }

        static bool SegCross(V2 a, V2 b, V2 c, V2 d)
        {
            Func<V2, V2, V2, double> cr = (o, u, v) => (u.X - o.X) * (v.Y - o.Y) - (u.Y - o.Y) * (v.X - o.X);
            double d1 = cr(c, d, a), d2 = cr(c, d, b), d3 = cr(a, b, c), d4 = cr(a, b, d);
            return ((d1 > 0) != (d2 > 0)) && ((d3 > 0) != (d4 > 0));
        }

        static bool RibOk(List<List<V2>> region, V2 A, V2 B, V2 e1, V2 e2, double need)
        {
            V2 m1 = (A + e1) * 0.5, m2 = (B + e2) * 0.5, mt = (e1 + e2) * 0.5;
            if (!InsideR(region, e1) || !InsideR(region, e2) || !InsideR(region, m1) || !InsideR(region, m2)) return false;
            // Spitze darf die gegenüberliegende Wand nicht berühren
            return DistR(region, e1) >= need && DistR(region, e2) >= need && DistR(region, mt) >= need;
        }

        static double Mod(double a, double m) { double r = a % m; return r < 0 ? r + m : r; }

        /// <summary>Punkt bei Bogenlänge s und Innen-Normale des Segments</summary>
        static void PointAt(List<V2> c, double[] S, double s, out V2 p, out V2 normal)
        {
            int n = c.Count;
            int lo = 0, hi = n - 1;
            while (lo < hi) { int mid = (lo + hi + 1) / 2; if (S[mid] <= s) lo = mid; else hi = mid - 1; }
            V2 a = c[lo], b = c[(lo + 1) % n];
            double seg = S[lo + 1] - S[lo];
            double t = seg < 1e-12 ? 0 : (s - S[lo]) / seg;
            p = a + (b - a) * t;
            normal = (b - a).LeftNormal();
        }
    }

    // ------------------------------------------------------------------ G-Code
    public class GStats
    {
        public double FilM, Grams, TimeS, PrintS, HeatS;
        /// <summary>Gewicht je Bauteil (g): [0] Wände, [1] Rippen, [2] Boden + Deckel, [3] Brim</summary>
        public double[] PartGrams = new double[4];
    }

    public static class GcodeWriter
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static string F3(double v) { return v.ToString("0.###", Inv); }
        static string F5(double v) { return v.ToString("0.#####", Inv); }

        public static string Write(SliceResult r, Settings s, out GStats st)
        {
            st = new GStats();
            var sb = new StringBuilder(1 << 22);
            double fa = Math.PI * Math.Pow(s.FilDia / 2, 2), flow = s.Flow / 100, w = s.LineW;
            double E = 0, cx = 0, cy = 0, cz = 2, time = 0;
            // Extrusion je Bauteil: Wände und Rippen der Spirale, alle flachen Schichten (Boden + Deckel), Brim
            var Ecat = new double[4];
            Func<bool, byte, int> cat = (spiral, k) => k == 3 ? 3 : !spiral ? 2 : (k == 1 || k == 4) ? 1 : 0;
            Func<string, string> sub = t => t.Replace("{NOZZLE}", F3(s.NozzleT)).Replace("{BED}", F3(s.BedT)).Replace("\r", "");

            sb.Append("; Seamless Slicer - Vasenmodus mit Kreuzrippen\n");
            sb.Append("; Schicht " + F3(s.LayerH) + " mm, Wand " + F3(w) + " mm, Rippenzug " + F3(s.RibW) + " mm, Rippen " + F3(s.RibDepth) + " mm tief, Abstand " + F3(s.RibSpacing) + " mm, Winkel " + F3(s.RibAngle) + " Grad\n");
            sb.Append("M82 ; absolute Extrusion\n");
            sb.Append(sub(s.StartG)).Append('\n');
            sb.Append("G92 E0\nM106 S0\n");
            if (s.Accel > 0) sb.Append("M204 S").Append((int)Math.Round(s.Accel)).Append(" ; Beschleunigung\n");
            int travelF = (int)Math.Round(s.TravelSpeed * 60);

            // Zeitabschätzung mit Beschleunigung: an Knicken wird je nach Winkel abgebremst
            double accel = s.Accel > 0 ? s.Accel : 500;
            double pdx = 0, pdy = 0; bool hasDir = false;
            Func<double, double, double, double, double> moveT = (dx, dy, d, v) =>
            {
                if (d < 1e-9) return 0;
                double dl = Math.Sqrt(dx * dx + dy * dy);
                if (dl < 1e-6) return d / v;
                double ux = dx / dl, uy = dy / dl, t = d / v;
                double c = hasDir ? pdx * ux + pdy * uy : -1; // ohne Vorrichtung: aus dem Stand
                double lost = v / accel * (1 - c) / 2;       // 0 bei gerader Linie, v/a bei Umkehr
                double dAcc = v * v / accel;                   // Strecke zum Beschleunigen + Bremsen
                if (d < dAcc * (1 - c) / 2) lost = Math.Max(lost, 2 * Math.Sqrt(d / accel) - d / v);
                pdx = ux; pdy = uy; hasDir = true;
                return t + lost;
            };
            Func<double, double> travelT = d => { hasDir = false; return d < 1e-9 ? 0 : d / s.TravelSpeed + s.TravelSpeed / accel; };

            for (int li = 0; li < r.Layers.Count; li++)
            {
                var L = r.Layers[li];
                sb.Append(";LAYER:").Append(li).Append('\n');
                if (li == 2) sb.Append("M106 S").Append((int)Math.Round(Math.Max(0, Math.Min(100, s.Fan)) * 2.55)).Append('\n');
                double lh = li == 0 ? s.FirstH : s.LayerH;
                // Linienbreite je Art: Rippen-Züge schmaler als Wand/Boden/Brim
                Func<byte, double> lw = k => (k == 1 || k == 4) ? s.RibW : w;   // 4 = Opferbrücke (2 Züge wie eine Rippe)
                Func<byte, double> eperK = k => lw(k) * lh * flow / fa;
                double eper = eperK(0);
                int layerIdx = li;
                // Geschwindigkeit je Linienart, begrenzt durch max. Volumenstrom
                Func<byte, double> baseSpd = k => Math.Min(s.MaxFlow > 0 ? s.MaxFlow / (lw(k) * lh * flow) : double.MaxValue,
                    layerIdx == 0 ? s.FirstSpeed : ((k == 1 || k == 4) ? s.RibSpeed : (k == 2 ? s.InfillSpeed : s.Speed)));
                double lt = 0;
                foreach (var stk in L.Strokes) for (int i = 1; i < stk.Pts.Count; i++) lt += D(stk.Pts[i - 1], stk.Pts[i]) / baseSpd(stk.Pts[i].Kind);
                double factor = (s.MinLayerTime > 0 && lt > 0 && lt < s.MinLayerTime) ? lt / s.MinLayerTime : 1;
                Func<byte, double> spd = k => Math.Max(5, baseSpd(k) * factor);
                int curF = -1;
                Func<byte, string> Fpart = k =>
                {
                    int f = (int)Math.Round(spd(k) * 60);
                    if (f == curF) return "";
                    curF = f; return " F" + f;
                };

                if (!L.Spiral)
                {
                    // Erste Deckelschicht über der Spirale: Die Wand darunter steigt über den Umfang um eine
                    // Schicht an, die flache Wand darüber liegt deshalb mal eine, mal fast zwei Schichten höher.
                    // Fluss je Punkt an den echten Abstand zur Wand darunter anpassen -> keine Lücke, ebener Deckel.
                    List<double[]> under = null;
                    if (li > 0 && r.Layers[li - 1].Spiral)
                    {
                        under = new List<double[]>();
                        var U = r.Layers[li - 1];
                        foreach (var us in U.Strokes)
                        {
                            double tl0 = 0, acc0 = 0;
                            for (int i = 1; i < us.Pts.Count; i++) tl0 += D(us.Pts[i - 1], us.Pts[i]);
                            for (int i = 0; i < us.Pts.Count; i++)
                            {
                                if (i > 0) acc0 += D(us.Pts[i - 1], us.Pts[i]);
                                var q = us.Pts[i];
                                double f = q.F >= 0 ? q.F : (tl0 > 0 ? acc0 / tl0 : 1);
                                // Wandabschnitt (Ende ist Wand) als Strecke mit Höhe an beiden Enden
                                if (i > 0 && q.Kind == 0 && !(q.Thin >= 1 && us.Pts[i - 1].Thin >= 1))   // Fahrt ohne Material zählt nicht
                                {
                                    var a0 = us.Pts[i - 1];
                                    double fa0 = a0.F >= 0 ? a0.F : (tl0 > 0 ? (acc0 - D(a0, q)) / tl0 : 1);
                                    under.Add(new[] { a0.X, a0.Y, U.Z0 + (U.Z1 - U.Z0) * fa0, q.X, q.Y, U.Z0 + (U.Z1 - U.Z0) * f });
                                }
                            }
                        }
                        if (under.Count == 0) under = null;
                    }
                    // Schichtdicke der flachen Wand an (x, y): Abstand zur Spiralwand direkt darunter
                    // Liegen an einer Stelle mehrere Züge übereinander (Spiralrunde + flache Auslaufrunde darauf), zählt der höchste.
                    Func<double, double, double> thick = (x, y) =>
                    {
                        double bd = double.MaxValue;
                        var ds = new double[under.Count]; var zs = new double[under.Count];
                        for (int ui = 0; ui < under.Count; ui++)
                        {
                            var u = under[ui];
                            double ex = u[3] - u[0], ey = u[4] - u[1], l2 = ex * ex + ey * ey;
                            double t = l2 < 1e-12 ? 0 : Math.Max(0, Math.Min(1, ((x - u[0]) * ex + (y - u[1]) * ey) / l2));
                            double dx = u[0] + t * ex - x, dy = u[1] + t * ey - y;
                            ds[ui] = Math.Sqrt(dx * dx + dy * dy); zs[ui] = u[2] + t * (u[5] - u[2]);
                            bd = Math.Min(bd, ds[ui]);
                        }
                        if (bd > 2) return lh;                                  // keine Wand darunter in der Nähe
                        double bz = double.MinValue;
                        for (int ui = 0; ui < under.Count; ui++) if (ds[ui] <= bd + 0.15) bz = Math.Max(bz, zs[ui]);
                        return Math.Max(lh * 0.5, Math.Min(2 * lh, L.Z1 - bz));
                    };
                    foreach (var stk in L.Strokes)
                    {
                        var p0 = stk.Pts[0];
                        double d = Math.Sqrt((p0.X - cx) * (p0.X - cx) + (p0.Y - cy) * (p0.Y - cy));
                        if (d > 0.01 || Math.Abs(cz - L.Z1) > 1e-6)
                        {
                            bool ret = d > 2 && s.Retract > 0;
                            if (ret) sb.Append("G1 E").Append(F5(E - s.Retract)).Append(" F2400\n");
                            sb.Append("G0 X").Append(F3(p0.X)).Append(" Y").Append(F3(p0.Y)).Append(" Z").Append(F3(L.Z1)).Append(" F").Append(travelF).Append('\n');
                            if (ret) sb.Append("G1 E").Append(F5(E)).Append(" F2400\n");
                            time += travelT(d) + (ret ? 0.7 : 0);
                            curF = -1;
                            cx = p0.X; cy = p0.Y; cz = L.Z1;
                        }
                        for (int i = 1; i < stk.Pts.Count; i++)
                        {
                            var p = stk.Pts[i];
                            double dd = D(stk.Pts[i - 1], p);
                            if (under != null && p.Kind == 0)
                            {
                                // in kurze Stücke teilen, damit der Fluss der ansteigenden Wand darunter folgt
                                var a = stk.Pts[i - 1]; int m = Math.Max(1, (int)Math.Ceiling(dd / 1.0));
                                for (int q = 1; q <= m; q++)
                                {
                                    double x = a.X + (p.X - a.X) * q / m, y = a.Y + (p.Y - a.Y) * q / m, xm = a.X + (p.X - a.X) * (q - 0.5) / m, ym = a.Y + (p.Y - a.Y) * (q - 0.5) / m;
                                    double deW = dd / m * eperK(0) * thick(xm, ym) / lh;
                                    E += deW; Ecat[2] += deW; time += moveT(x - cx, y - cy, dd / m, spd(0));
                                    sb.Append("G1 X").Append(F3(x)).Append(" Y").Append(F3(y)).Append(" E").Append(F5(E)).Append(Fpart(0)).Append('\n');
                                    cx = x; cy = y;
                                }
                                continue;
                            }
                            double de = dd * eperK(p.Kind);
                            E += de; Ecat[cat(false, p.Kind)] += de; time += moveT(p.X - cx, p.Y - cy, dd, spd(p.Kind));
                            sb.Append("G1 X").Append(F3(p.X)).Append(" Y").Append(F3(p.Y)).Append(" E").Append(F5(E)).Append(Fpart(p.Kind)).Append('\n');
                            cx = p.X; cy = p.Y;
                        }
                    }
                }
                else
                {
                    var stk = L.Strokes[0];
                    var p0 = stk.Pts[0];
                    bool prevSpiral = li > 0 && r.Layers[li - 1].Spiral;
                    double d0 = Math.Sqrt((p0.X - cx) * (p0.X - cx) + (p0.Y - cy) * (p0.Y - cy));
                    if (!prevSpiral || d0 > 3)
                    {
                        bool ret = d0 > 2 && s.Retract > 0;
                        if (ret) sb.Append("G1 E").Append(F5(E - s.Retract)).Append(" F2400\n");
                        sb.Append("G0 X").Append(F3(p0.X)).Append(" Y").Append(F3(p0.Y)).Append(" Z").Append(F3(L.Z0)).Append(" F").Append(travelF).Append('\n');
                        if (ret) sb.Append("G1 E").Append(F5(E)).Append(" F2400\n");
                        time += travelT(d0) + (ret ? 0.7 : 0);
                        curF = -1;
                        cx = p0.X; cy = p0.Y;
                    }
                    else
                    {
                        E += d0 * eper; Ecat[0] += d0 * eper; time += moveT(p0.X - cx, p0.Y - cy, d0, spd(0));
                        sb.Append("G1 X").Append(F3(p0.X)).Append(" Y").Append(F3(p0.Y)).Append(" Z").Append(F3(L.Z0)).Append(" E").Append(F5(E)).Append(Fpart(0)).Append('\n');
                    }
                    double tl = 0;
                    for (int i = 1; i < stk.Pts.Count; i++) tl += D(stk.Pts[i - 1], stk.Pts[i]);
                    double acc = 0;
                    for (int i = 1; i < stk.Pts.Count; i++)
                    {
                        var p = stk.Pts[i];
                        double dd = D(stk.Pts[i - 1], p);
                        acc += dd;
                        // Höhe je Punkt aus seiner Lage auf der eigenen Wand (sonst aus der Pfadlänge)
                        double z = p.F >= 0 ? L.Z0 + (L.Z1 - L.Z0) * p.F
                                            : L.Z0 + (L.Z1 - L.Z0) * (tl > 0 ? acc / tl : 1);
                        // Auslaufrunde: nur so viel Material, wie bis zur Endhöhe fehlt (Dicke ändert sich linear entlang des Zugs)
                        double de = dd * eperK(p.Kind) * Math.Max(0, 1 - 0.5 * (stk.Pts[i - 1].Thin + p.Thin));
                        E += de; Ecat[cat(true, p.Kind)] += de; time += moveT(p.X - cx, p.Y - cy, dd, spd(p.Kind));
                        sb.Append("G1 X").Append(F3(p.X)).Append(" Y").Append(F3(p.Y)).Append(" Z").Append(F3(z)).Append(" E").Append(F5(E)).Append(Fpart(p.Kind)).Append('\n');
                        cx = p.X; cy = p.Y;
                    }
                    cz = L.Z1;
                }
            }
            sb.Append("G1 E").Append(F5(E - s.Retract)).Append(" F2400\n");
            sb.Append("G91\nG1 Z10 F1200\nG90\n");
            sb.Append(sub(s.EndG)).Append('\n');
            st.FilM = E / 1000;
            st.Grams = E * fa / 1000 * s.Density;
            for (int c = 0; c < 4; c++) st.PartGrams[c] = Ecat[c] * fa / 1000 * s.Density;
            st.PrintS = time;
            st.HeatS = 240; // Aufheizen, Referenzfahrt, Mesh laden, Priming (Schätzwert)
            st.TimeS = time + st.HeatS;
            // Kopfzeilen im Cura-Stil: viele Drucker-Displays (auch Creality) lesen Zeit/Temperaturen daraus
            var hd = new StringBuilder();
            hd.Append(";FLAVOR:Marlin\n");
            hd.Append(";TIME:").Append((int)Math.Round(st.TimeS)).Append('\n');
            hd.Append(";Filament used: ").Append(F5(E / 1000)).Append("m\n");
            hd.Append(";Layer height: ").Append(F3(s.LayerH)).Append('\n');
            hd.Append(";LAYER_COUNT:").Append(r.Layers.Count).Append('\n');
            hd.Append(";EXTRUDER_TRAIN.0.INITIAL_TEMPERATURE:").Append(F3(s.NozzleT)).Append('\n');
            hd.Append(";EXTRUDER_TRAIN.0.NOZZLE.DIAMETER:0.4\n");
            hd.Append(";BUILD_PLATE.INITIAL_TEMPERATURE:").Append(F3(s.BedT)).Append('\n');
            hd.Append(";MINX:").Append(F3(r.MinX)).Append("\n;MINY:").Append(F3(r.MinY)).Append("\n;MINZ:0\n");
            hd.Append(";MAXX:").Append(F3(r.MaxX)).Append("\n;MAXY:").Append(F3(r.MaxY)).Append("\n;MAXZ:").Append(F3(r.Height)).Append('\n');
            sb.Insert(0, hd.ToString());
            return sb.ToString();
        }

        static double D(PP a, PP b) { double dx = a.X - b.X, dy = a.Y - b.Y; return Math.Sqrt(dx * dx + dy * dy); }
    }
}
