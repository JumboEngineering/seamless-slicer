// Bambu Lab / OrcaSlicer .gcode.3mf Template Parser & Packer (100% client-side in .NET 10 WASM)
// Extracts printer profile, start/end G-code, AMS & bed config from a user-supplied template .gcode.3mf,
// injects Seamless Slicer's relative-extrusion (M83) spiral toolpaths with native Bambu feature/progress markers,
// safely adjusts Z-heights in end G-code, recomputes MD5, and updates slice_info.config + plate_N.json + thumbnails.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SeamlessSlicer.Wasm
{
    internal sealed class BambuTemplate
    {
        public byte[] ZipBytes;
        public string PlateGcodeEntry;   // e.g. "Metadata/plate_1.gcode"
        public string PlateMd5Entry;     // e.g. "Metadata/plate_1.gcode.md5"
        public string PlateJsonEntry;    // e.g. "Metadata/plate_1.json"
        public string PlatePngEntry;     // e.g. "Metadata/plate_1.png"
        public string PlateSmallPngEntry;// e.g. "Metadata/plate_1_small.png"
        public int PlateIndex = 1;

        public string PrinterName = "Bambu Lab";
        public double BedX = 256, BedY = 256, BedZ = 256;
        public double NozzleDia = 0.4, FilDia = 1.75, Density = 1.24;
        public double NozzleT = 220, BedT = 55;
        public double TemplateMaxZ = 20;
        public string ObjectId;

        public string PrefixGcode;       // Header + Config + Executable Start up to first ; CHANGE_LAYER
        public string SuffixGcode;       // Cleanup + End G-code up to ; EXECUTABLE_BLOCK_END
    }

    internal static class Bambu3mf
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static string F2(double v) => v.ToString("0.##", Inv);
        static string F3(double v) => v.ToString("0.###", Inv);
        static string F5(double v) => v.ToString("0.#####", Inv);

        public static BambuTemplate ParseTemplate(byte[] zipBytes)
        {
            if (zipBytes == null || zipBytes.Length < 22)
                throw new Exception("Die Datei ist keine gültige .gcode.3mf-Datei.");

            var tpl = new BambuTemplate { ZipBytes = zipBytes };
            string gcodeText = null;

            using (var ms = new MemoryStream(zipBytes, false))
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Read))
            {
                ZipArchiveEntry gcodeEntry = null;
                foreach (var entry in zip.Entries)
                {
                    var m = Regex.Match(entry.FullName, @"^Metadata/plate_(\d+)\.gcode$", RegexOptions.IgnoreCase);
                    if (m.Success)
                    {
                        gcodeEntry = entry;
                        tpl.PlateIndex = int.Parse(m.Groups[1].Value, Inv);
                        tpl.PlateGcodeEntry = entry.FullName;
                        tpl.PlateMd5Entry = "Metadata/plate_" + tpl.PlateIndex + ".gcode.md5";
                        tpl.PlateJsonEntry = "Metadata/plate_" + tpl.PlateIndex + ".json";
                        tpl.PlatePngEntry = "Metadata/plate_" + tpl.PlateIndex + ".png";
                        tpl.PlateSmallPngEntry = "Metadata/plate_" + tpl.PlateIndex + "_small.png";
                        break;
                    }
                }
                if (gcodeEntry == null)
                    throw new Exception("Diese .3mf-Datei enthält keinen geslicten G-Code (Metadata/plate_1.gcode). Bitte in Bambu Studio „Geslicete Platte exportieren (.gcode.3mf)“ wählen.");

                using (var sr = new StreamReader(gcodeEntry.Open(), Encoding.UTF8))
                    gcodeText = sr.ReadToEnd();
            }

            gcodeText = gcodeText.Replace("\r\n", "\n").Replace("\r", "\n");
            string[] lines = gcodeText.Split('\n');

            // 1. Read config metadata from ; CONFIG_BLOCK_START .. ; CONFIG_BLOCK_END
            var cfg = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            bool inCfg = false;
            double maxZ = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                string ln = lines[i];
                if (ln.StartsWith("; CONFIG_BLOCK_START")) { inCfg = true; continue; }
                if (ln.StartsWith("; CONFIG_BLOCK_END")) { inCfg = false; continue; }
                if (inCfg && ln.StartsWith("; "))
                {
                    int eq = ln.IndexOf('=');
                    if (eq > 2)
                    {
                        string k = ln.Substring(2, eq - 2).Trim();
                        string v = ln.Substring(eq + 1).Trim();
                        cfg[k] = v;
                    }
                }
                if (ln.StartsWith("; Z_HEIGHT:"))
                {
                    double z;
                    if (double.TryParse(ln.Substring(11).Trim(), NumberStyles.Float, Inv, out z) && z > maxZ)
                        maxZ = z;
                }
                if (tpl.ObjectId == null && ln.StartsWith("; model label id:"))
                {
                    tpl.ObjectId = ln.Substring(17).Trim();
                }
            }
            tpl.TemplateMaxZ = maxZ > 0 ? maxZ : 20;

            string GetCfg(string key) => cfg.TryGetValue(key, out var v) ? v : null;
            double FirstNum(string raw, double def)
            {
                if (string.IsNullOrEmpty(raw)) return def;
                var m = Regex.Match(raw, @"-?\d+(?:\.\d+)?");
                return m.Success && double.TryParse(m.Value, NumberStyles.Float, Inv, out var v) ? v : def;
            }

            // Printer display name
            string pModel = GetCfg("printer_settings_id");
            if (string.IsNullOrWhiteSpace(pModel)) pModel = GetCfg("printer_model");
            if (!string.IsNullOrWhiteSpace(pModel)) tpl.PrinterName = pModel.Trim('"');

            // Bed size from printable_area = 0x0,256x0,256x256,0x256
            string area = GetCfg("printable_area");
            if (!string.IsNullOrEmpty(area))
            {
                double maxX = 0, maxY = 0;
                foreach (Match pm in Regex.Matches(area, @"(-?\d+(?:\.\d+)?)x(-?\d+(?:\.\d+)?)"))
                {
                    if (double.TryParse(pm.Groups[1].Value, NumberStyles.Float, Inv, out var px) && px > maxX) maxX = px;
                    if (double.TryParse(pm.Groups[2].Value, NumberStyles.Float, Inv, out var py) && py > maxY) maxY = py;
                }
                if (maxX >= 50 && maxY >= 50) { tpl.BedX = maxX; tpl.BedY = maxY; }
            }
            double bedZ = FirstNum(GetCfg("printable_height"), 0);
            if (bedZ >= 50 && bedZ <= 1000) tpl.BedZ = bedZ;
            double noz = FirstNum(GetCfg("nozzle_diameter"), 0);
            if (noz >= 0.1 && noz <= 2.0) tpl.NozzleDia = noz;
            double fdia = FirstNum(GetCfg("filament_diameter"), 0);
            if (fdia >= 1.0 && fdia <= 3.5) tpl.FilDia = fdia;
            double dens = FirstNum(GetCfg("filament_density"), 0);
            if (dens >= 0.2 && dens <= 5.0) tpl.Density = dens;
            double nt = FirstNum(GetCfg("nozzle_temperature"), FirstNum(GetCfg("nozzle_temperature_initial_layer"), 0));
            if (nt >= 140 && nt <= 380) tpl.NozzleT = nt;

            // Pick bed temp matching curr_bed_type if present
            string bedType = GetCfg("curr_bed_type") ?? "";
            double bt = 0;
            if (bedType.IndexOf("Textured", StringComparison.OrdinalIgnoreCase) >= 0) bt = FirstNum(GetCfg("textured_plate_temp"), 0);
            else if (bedType.IndexOf("Cool", StringComparison.OrdinalIgnoreCase) >= 0) bt = FirstNum(GetCfg("cool_plate_temp"), 0);
            else if (bedType.IndexOf("Engineering", StringComparison.OrdinalIgnoreCase) >= 0) bt = FirstNum(GetCfg("eng_plate_temp"), 0);
            if (bt <= 0) bt = FirstNum(GetCfg("hot_plate_temp"), FirstNum(GetCfg("textured_plate_temp"), FirstNum(GetCfg("cool_plate_temp"), tpl.BedT)));
            if (bt > 0) tpl.BedT = bt;

            // 2. Find split points: first "; CHANGE_LAYER" and end block after last printing layer
            int firstLayerLine = -1;
            int lastLayerLine = -1;
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].Trim() == "; CHANGE_LAYER")
                {
                    if (firstLayerLine < 0) firstLayerLine = i;
                    lastLayerLine = i;
                }
            }
            if (firstLayerLine < 0)
                throw new Exception("Konnte den Schichtbeginn (; CHANGE_LAYER) in der Vorlage nicht finden.");

            // Find end block start after lastLayerLine:
            // Prefer "; stop printing object" (the line right after it or M625/M981/M106 cleanup) or last "; FEATURE: Custom"
            int endLine = -1;
            int lastFeatureCustom = -1;
            int lastStopObj = -1;
            int lastSpaghettiOff = -1;
            for (int i = lastLayerLine + 1; i < lines.Length; i++)
            {
                string t = lines[i].Trim();
                if (t == "; FEATURE: Custom") lastFeatureCustom = i;
                if (t.StartsWith("; stop printing object")) lastStopObj = i;
                if (t.StartsWith("M981 S0")) lastSpaghettiOff = i;
            }
            if (lastStopObj > 0 && lastFeatureCustom > lastStopObj)
            {
                // Include M625, M106 S0, M981 S0, and "; FEATURE: Custom" .. end, skipping "; stop printing object" itself (we emit our own)
                endLine = lastStopObj + 1;
            }
            else if (lastSpaghettiOff > 0 && lastFeatureCustom >= lastSpaghettiOff)
            {
                endLine = lastSpaghettiOff;
            }
            else if (lastFeatureCustom > 0)
            {
                endLine = lastFeatureCustom;
            }
            else
            {
                throw new Exception("Konnte den End-G-Code (; FEATURE: Custom) in der Vorlage nicht finden.");
            }

            tpl.PrefixGcode = string.Join("\n", lines, 0, firstLayerLine);
            tpl.SuffixGcode = string.Join("\n", lines, endLine, lines.Length - endLine);
            return tpl;
        }

        internal static string FormatDurationBambu(double totalSeconds)
        {
            int s = Math.Max(1, (int)Math.Round(totalSeconds));
            int h = s / 3600;
            int m = (s % 3600) / 60;
            int sec = s % 60;
            if (h > 0) return string.Format(Inv, "{0}h {1}m {2}s", h, m, sec);
            if (m > 0) return string.Format(Inv, "{0}m {1}s", m, sec);
            return string.Format(Inv, "{0}s", sec);
        }

        /// <summary>Updates header comments and G29 A bed-leveling footprint in the prefix.</summary>
        static string PatchHeader(string prefix, SliceResult r, Settings s, GStats st)
        {
            string printDur = FormatDurationBambu(st.PrintS);
            string totalDur = FormatDurationBambu(st.TimeS);
            string res = Regex.Replace(
                prefix,
                @"^; model printing time:.*$",
                "; model printing time: " + printDur + "; total estimated time: " + totalDur,
                RegexOptions.Multiline);
            res = Regex.Replace(
                res,
                @"^; total layer number:.*$",
                "; total layer number: " + r.Layers.Count,
                RegexOptions.Multiline);
            // Update Bambu P1/X1 selective bed-leveling area (G29 A X.. Y.. I.. J..) to the real model footprint
            double bx = Math.Max(5.0, Math.Min(s.BedX - 25.0, r.MinX));
            double by = Math.Max(5.0, Math.Min(s.BedY - 25.0, r.MinY));
            double sx = Math.Max(20.0, Math.Min(s.BedX - 5.0 - bx, r.MaxX - r.MinX));
            double sy = Math.Max(20.0, Math.Min(s.BedY - 5.0 - by, r.MaxY - r.MinY));
            res = Regex.Replace(
                res,
                @"\bG29\s+A\s+X-?\d+(?:\.\d+)?\s+Y-?\d+(?:\.\d+)?\s+I-?\d+(?:\.\d+)?\s+J-?\d+(?:\.\d+)?",
                string.Format(Inv, "G29 A X{0} Y{1} I{2} J{3}", F2(bx), F2(by), F2(sx), F2(sy)));
            return res;
        }

        /// <summary>
        /// Safely rewrites absolute G0/G1 Z-moves in Bambu end G-code (e.g. G1 Z{max_layer_z + 0.5}, G1 Z{max_layer_z + 100})
        /// so a taller Seamless Slicer part can NEVER be crashed into by Z-values baked from a small template cube.
        /// </summary>
        internal static string PatchEndGcodeZ(string suffix, double templateMaxZ, double newMaxZ, double bedZ)
        {
            double safeFloor = Math.Min(bedZ, newMaxZ + 0.5);
            double maxDropZ = bedZ >= 250.0 ? bedZ - 6.0 : bedZ;
            string[] lines = suffix.Split('\n');
            bool relative = false;
            var rxZ = new Regex(@"(\bZ)(-?\d+(?:\.\d+)?)", RegexOptions.IgnoreCase);

            for (int i = 0; i < lines.Length; i++)
            {
                string raw = lines[i];
                int sc = raw.IndexOf(';');
                string code = sc >= 0 ? raw.Substring(0, sc) : raw;
                string trimmed = code.Trim();
                if (trimmed.Length == 0) continue;

                if (Regex.IsMatch(trimmed, @"^G91\b")) { relative = true; continue; }
                if (Regex.IsMatch(trimmed, @"^G90\b")) { relative = false; continue; }

                if (!relative && Regex.IsMatch(trimmed, @"^G[01]\b") && rxZ.IsMatch(code))
                {
                    string comment = sc >= 0 ? raw.Substring(sc) : "";
                    string patched = rxZ.Replace(code, m =>
                    {
                        double oldZ;
                        if (!double.TryParse(m.Groups[2].Value, NumberStyles.Float, Inv, out oldZ))
                            return m.Value;
                        double targetZ = oldZ;
                        // Check if this Z move was relative to templateMaxZ (like +0.5, +2, +98, +100)
                        if (Math.Abs(oldZ - templateMaxZ) <= 110.0)
                        {
                            double delta = oldZ - templateMaxZ;
                            double cap = delta >= 50.0
                                ? Math.Max(safeFloor, delta < 99.5 && bedZ >= 250.0 ? maxDropZ - 2.0 : maxDropZ)
                                : bedZ;
                            targetZ = Math.Min(cap, Math.Max(safeFloor, newMaxZ + delta));
                        }
                        else if (oldZ < safeFloor)
                        {
                            // Absolute safety floor: never plunge below the finished print!
                            targetZ = safeFloor;
                        }
                        if (targetZ > bedZ) targetZ = bedZ;
                        return m.Groups[1].Value + F2(targetZ);
                    });
                    lines[i] = patched + comment;
                }
            }
            return string.Join("\n", lines);
        }

        static string FeatureName(byte kind, bool spiral)
        {
            switch (kind)
            {
                case 3: return "Brim";
                case 2: return "Internal solid infill";
                case 1: return "Sparse infill";
                case 4: return "Sparse infill";
                default: return "Outer wall";
            }
        }

        /// <summary>Generates Bambu/Orca-native relative-extrusion (M83) print body without machine start/end G-code.</summary>
        public static string WriteBambuBody(SliceResult r, Settings s, out GStats st, BambuTemplate tpl, double estTotalS)
        {
            st = new GStats();
            var sb = new StringBuilder(1 << 22);
            double fa = Math.PI * Math.Pow(s.FilDia / 2, 2), flow = s.Flow / 100, w = s.LineW;
            double totalE = 0, cx = -999, cy = -999, cz = -999, time = 0;
            var Ecat = new double[4];
            Func<bool, byte, int> cat = (spiral, k) => k == 3 ? 3 : !spiral ? 2 : (k == 1 || k == 4) ? 1 : 0;

            if (estTotalS < 1.0) estTotalS = Math.Max(1.0, r.Layers.Count * Math.Max(s.MinLayerTime, 4.0));

            sb.Append("; Seamless Slicer - Bambu .gcode.3mf body (M83 relative extrusion)\n");
            sb.Append("G90\nG21\nM83 ; use relative distances for extrusion\nG92 E0\n");

            // Respect user's temperature changes if different from the template
            if (Math.Abs(s.BedT - tpl.BedT) >= 1.0)
                sb.Append("M140 S").Append(F3(s.BedT)).Append('\n');
            if (Math.Abs(s.NozzleT - tpl.NozzleT) >= 1.0)
            {
                sb.Append(Math.Abs(s.NozzleT - tpl.NozzleT) > 5.0 ? "M109 S" : "M104 S")
                  .Append(F3(s.NozzleT)).Append('\n');
            }

            if (s.Accel > 0) sb.Append("M204 S").Append((int)Math.Round(s.Accel)).Append('\n');
            int travelF = (int)Math.Round(s.TravelSpeed * 60);

            double accel = s.Accel > 0 ? s.Accel : 500;
            double pdx = 0, pdy = 0; bool hasDir = false;
            Func<double, double, double, double, double> moveT = (dx, dy, d, v) =>
            {
                if (d < 1e-9) return 0;
                double dl = Math.Sqrt(dx * dx + dy * dy);
                if (dl < 1e-6) return d / v;
                double ux = dx / dl, uy = dy / dl, t = d / v;
                double c = hasDir ? pdx * ux + pdy * uy : -1;
                double lost = v / accel * (1 - c) / 2;
                double dAcc = v * v / accel;
                if (d < dAcc * (1 - c) / 2) lost = Math.Max(lost, 2 * Math.Sqrt(d / accel) - d / v);
                pdx = ux; pdy = uy; hasDir = true;
                return t + lost;
            };
            Func<double, double> travelT = d => { hasDir = false; return d < 1e-9 ? 0 : d / s.TravelSpeed + s.TravelSpeed / accel; };

            string curFeature = null;
            bool startedObj = false;
            int lastPct = -1;

            void EmitFeature(byte kind, bool spiral, double lineWidth)
            {
                string feat = FeatureName(kind, spiral);
                if (feat != curFeature)
                {
                    curFeature = feat;
                    sb.Append("; FEATURE: ").Append(feat).Append('\n');
                    sb.Append("; LINE_WIDTH: ").Append(F3(lineWidth)).Append('\n');
                }
            }

            for (int li = 0; li < r.Layers.Count; li++)
            {
                var L = r.Layers[li];
                double lh = li == 0 ? s.FirstH : s.LayerH;

                sb.Append("; CHANGE_LAYER\n");
                sb.Append("; Z_HEIGHT: ").Append(F3(L.Z1)).Append('\n');
                sb.Append("; LAYER_HEIGHT: ").Append(F3(lh)).Append('\n');
                sb.Append("; layer num/total_layer_count: ").Append(li + 1).Append('/').Append(r.Layers.Count).Append('\n');
                sb.Append("M73 L").Append(li + 1).Append('\n');
                sb.Append("M991 S0 P").Append(li).Append(" ;notify layer change\n");

                int pct = Math.Min(99, Math.Max(0, (int)Math.Round(100.0 * time / estTotalS)));
                if (pct != lastPct || li == 0)
                {
                    lastPct = pct;
                    int remMin = Math.Max(0, (int)Math.Ceiling((estTotalS - time) / 60.0));
                    sb.Append("M73 P").Append(pct).Append(" R").Append(remMin).Append('\n');
                }

                if (li == 0)
                {
                    sb.Append("M106 P1 S0\n");
                }
                else if (li == 2)
                {
                    int fanPwm = (int)Math.Round(Math.Max(0, Math.Min(100, s.Fan)) * 2.55);
                    sb.Append("M106 P1 S").Append(fanPwm).Append('\n');
                }

                if (!startedObj && !string.IsNullOrEmpty(tpl.ObjectId))
                {
                    startedObj = true;
                    sb.Append("; start printing object, unique label id: ").Append(tpl.ObjectId).Append('\n');
                }

                Func<byte, double> lw = k => (k == 1 || k == 4) ? s.RibW : w;
                Func<byte, double> eperK = k => lw(k) * lh * flow / fa;
                double eper = eperK(0);
                int layerIdx = li;
                Func<byte, double> baseSpd = k => Math.Min(s.MaxFlow > 0 ? s.MaxFlow / (lw(k) * lh * flow) : double.MaxValue,
                    layerIdx == 0 ? s.FirstSpeed : ((k == 1 || k == 4) ? s.RibSpeed : (k == 2 ? s.InfillSpeed : s.Speed)));
                double lt = 0;
                foreach (var stk in L.Strokes)
                    for (int i = 1; i < stk.Pts.Count; i++)
                        lt += Dist(stk.Pts[i - 1], stk.Pts[i]) / baseSpd(stk.Pts[i].Kind);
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
                    List<double[]> under = null;
                    if (li > 0 && r.Layers[li - 1].Spiral)
                    {
                        under = new List<double[]>();
                        var U = r.Layers[li - 1];
                        foreach (var us in U.Strokes)
                        {
                            double tl0 = 0, acc0 = 0;
                            for (int i = 1; i < us.Pts.Count; i++) tl0 += Dist(us.Pts[i - 1], us.Pts[i]);
                            for (int i = 0; i < us.Pts.Count; i++)
                            {
                                if (i > 0) acc0 += Dist(us.Pts[i - 1], us.Pts[i]);
                                var q = us.Pts[i];
                                double f = q.F >= 0 ? q.F : (tl0 > 0 ? acc0 / tl0 : 1);
                                if (i > 0 && q.Kind == 0 && !(q.Thin >= 1 && us.Pts[i - 1].Thin >= 1))
                                {
                                    var a0 = us.Pts[i - 1];
                                    double fa0 = a0.F >= 0 ? a0.F : (tl0 > 0 ? (acc0 - Dist(a0, q)) / tl0 : 1);
                                    under.Add(new[] { a0.X, a0.Y, U.Z0 + (U.Z1 - U.Z0) * fa0, q.X, q.Y, U.Z0 + (U.Z1 - U.Z0) * f });
                                }
                            }
                        }
                        if (under.Count == 0) under = null;
                    }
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
                        if (bd > 2) return lh;
                        double bz = double.MinValue;
                        for (int ui = 0; ui < under.Count; ui++) if (ds[ui] <= bd + 0.15) bz = Math.Max(bz, zs[ui]);
                        return Math.Max(lh * 0.5, Math.Min(2 * lh, L.Z1 - bz));
                    };

                    foreach (var stk in L.Strokes)
                    {
                        if (stk.Pts.Count == 0) continue;
                        var p0 = stk.Pts[0];
                        bool firstMoveEver = cx < -500;
                        double d = firstMoveEver ? 100.0 : Math.Sqrt((p0.X - cx) * (p0.X - cx) + (p0.Y - cy) * (p0.Y - cy));
                        if (firstMoveEver)
                        {
                            // Safe lift + XY travel + lower to first layer height
                            sb.Append("G0 Z").Append(F3(L.Z1 + 2.0)).Append(" F3000\n");
                            sb.Append("G0 X").Append(F3(p0.X)).Append(" Y").Append(F3(p0.Y)).Append(" F").Append(travelF).Append('\n');
                            sb.Append("G0 Z").Append(F3(L.Z1)).Append(" F1200\n");
                            curF = -1; cx = p0.X; cy = p0.Y; cz = L.Z1;
                        }
                        else if (d > 0.01 || Math.Abs(cz - L.Z1) > 1e-6)
                        {
                            bool ret = d > 2 && s.Retract > 0;
                            if (ret) sb.Append("G1 E-").Append(F5(s.Retract)).Append(" F2400\n");
                            sb.Append("G0 X").Append(F3(p0.X)).Append(" Y").Append(F3(p0.Y)).Append(" Z").Append(F3(L.Z1)).Append(" F").Append(travelF).Append('\n');
                            if (ret) sb.Append("G1 E").Append(F5(s.Retract)).Append(" F2400\n");
                            time += travelT(d) + (ret ? 0.7 : 0);
                            curF = -1; cx = p0.X; cy = p0.Y; cz = L.Z1;
                        }

                        for (int i = 1; i < stk.Pts.Count; i++)
                        {
                            var p = stk.Pts[i];
                            EmitFeature(p.Kind, false, lw(p.Kind));
                            double dd = Dist(stk.Pts[i - 1], p);
                            if (under != null && p.Kind == 0)
                            {
                                var a = stk.Pts[i - 1]; int m = Math.Max(1, (int)Math.Ceiling(dd / 1.0));
                                for (int q = 1; q <= m; q++)
                                {
                                    double x = a.X + (p.X - a.X) * q / m, y = a.Y + (p.Y - a.Y) * q / m;
                                    double xm = a.X + (p.X - a.X) * (q - 0.5) / m, ym = a.Y + (p.Y - a.Y) * (q - 0.5) / m;
                                    double deW = dd / m * eperK(0) * thick(xm, ym) / lh;
                                    totalE += deW; Ecat[2] += deW; time += moveT(x - cx, y - cy, dd / m, spd(0));
                                    sb.Append("G1 X").Append(F3(x)).Append(" Y").Append(F3(y)).Append(" E").Append(F5(deW)).Append(Fpart(0)).Append('\n');
                                    cx = x; cy = y;
                                }
                                continue;
                            }
                            double de = dd * eperK(p.Kind) * Math.Max(0, 1 - 0.5 * (stk.Pts[i - 1].Thin + p.Thin));
                            totalE += de; Ecat[cat(false, p.Kind)] += de; time += moveT(p.X - cx, p.Y - cy, dd, spd(p.Kind));
                            if (de > 1e-7)
                                sb.Append("G1 X").Append(F3(p.X)).Append(" Y").Append(F3(p.Y)).Append(" E").Append(F5(de)).Append(Fpart(p.Kind)).Append('\n');
                            else
                                sb.Append("G0 X").Append(F3(p.X)).Append(" Y").Append(F3(p.Y)).Append(Fpart(p.Kind)).Append('\n');
                            cx = p.X; cy = p.Y;
                        }
                    }
                }
                else
                {
                    var stk = L.Strokes[0];
                    var p0 = stk.Pts[0];
                    bool firstMoveEver = cx < -500;
                    bool prevSpiral = li > 0 && r.Layers[li - 1].Spiral;
                    double d0 = firstMoveEver ? 100.0 : Math.Sqrt((p0.X - cx) * (p0.X - cx) + (p0.Y - cy) * (p0.Y - cy));
                    if (firstMoveEver)
                    {
                        sb.Append("G0 Z").Append(F3(L.Z0 + 2.0)).Append(" F3000\n");
                        sb.Append("G0 X").Append(F3(p0.X)).Append(" Y").Append(F3(p0.Y)).Append(" F").Append(travelF).Append('\n');
                        sb.Append("G0 Z").Append(F3(L.Z0)).Append(" F1200\n");
                        curF = -1; cx = p0.X; cy = p0.Y;
                    }
                    else if (!prevSpiral || d0 > 3)
                    {
                        bool ret = d0 > 2 && s.Retract > 0;
                        if (ret) sb.Append("G1 E-").Append(F5(s.Retract)).Append(" F2400\n");
                        sb.Append("G0 X").Append(F3(p0.X)).Append(" Y").Append(F3(p0.Y)).Append(" Z").Append(F3(L.Z0)).Append(" F").Append(travelF).Append('\n');
                        if (ret) sb.Append("G1 E").Append(F5(s.Retract)).Append(" F2400\n");
                        time += travelT(d0) + (ret ? 0.7 : 0);
                        curF = -1; cx = p0.X; cy = p0.Y;
                    }
                    else if (d0 > 1e-6)
                    {
                        EmitFeature(0, true, w);
                        double de0 = d0 * eper;
                        totalE += de0; Ecat[0] += de0; time += moveT(p0.X - cx, p0.Y - cy, d0, spd(0));
                        sb.Append("G1 X").Append(F3(p0.X)).Append(" Y").Append(F3(p0.Y)).Append(" Z").Append(F3(L.Z0)).Append(" E").Append(F5(de0)).Append(Fpart(0)).Append('\n');
                        cx = p0.X; cy = p0.Y;
                    }

                    double tl = 0;
                    for (int i = 1; i < stk.Pts.Count; i++) tl += Dist(stk.Pts[i - 1], stk.Pts[i]);
                    double acc = 0;
                    for (int i = 1; i < stk.Pts.Count; i++)
                    {
                        var p = stk.Pts[i];
                        EmitFeature(p.Kind, true, lw(p.Kind));
                        double dd = Dist(stk.Pts[i - 1], p);
                        acc += dd;
                        double z = p.F >= 0 ? L.Z0 + (L.Z1 - L.Z0) * p.F
                                            : L.Z0 + (L.Z1 - L.Z0) * (tl > 0 ? acc / tl : 1);
                        double de = dd * eperK(p.Kind) * Math.Max(0, 1 - 0.5 * (stk.Pts[i - 1].Thin + p.Thin));
                        totalE += de; Ecat[cat(true, p.Kind)] += de; time += moveT(p.X - cx, p.Y - cy, dd, spd(p.Kind));
                        if (de > 1e-7)
                            sb.Append("G1 X").Append(F3(p.X)).Append(" Y").Append(F3(p.Y)).Append(" Z").Append(F3(z)).Append(" E").Append(F5(de)).Append(Fpart(p.Kind)).Append('\n');
                        else
                            sb.Append("G0 X").Append(F3(p.X)).Append(" Y").Append(F3(p.Y)).Append(" Z").Append(F3(z)).Append(Fpart(p.Kind)).Append('\n');
                        cx = p.X; cy = p.Y;
                    }
                    cz = L.Z1;
                }
            }

            if (s.Retract > 0) sb.Append("G1 E-").Append(F5(s.Retract)).Append(" F2400\n");
            if (startedObj && !string.IsNullOrEmpty(tpl.ObjectId))
                sb.Append("; stop printing object, unique label id: ").Append(tpl.ObjectId).Append('\n');

            st.FilM = totalE / 1000;
            st.Grams = totalE * fa / 1000 * s.Density;
            for (int c = 0; c < 4; c++) st.PartGrams[c] = Ecat[c] * fa / 1000 * s.Density;
            st.PrintS = time;
            st.HeatS = 240;
            st.TimeS = time + st.HeatS;
            return sb.ToString();
        }

        static string PatchSliceInfoXml(string xml, int predSeconds, double grams, double filM, string modelName)
        {
            string safeName = (modelName ?? "SeamlessSlicer").Replace("&", "&amp;").Replace("\"", "&quot;").Replace("<", "&lt;").Replace(">", "&gt;");
            string res = Regex.Replace(xml, @"(<metadata\s+key=""prediction""\s+value="")[^""]*("")", "${1}" + predSeconds + "${2}");
            res = Regex.Replace(res, @"(<metadata\s+key=""weight""\s+value="")[^""]*("")", "${1}" + grams.ToString("0.00", Inv) + "${2}");
            res = Regex.Replace(res, @"(\bused_m="")[^""]*("")", "${1}" + filM.ToString("0.00", Inv) + "${2}");
            res = Regex.Replace(res, @"(\bused_g="")[^""]*("")", "${1}" + grams.ToString("0.00", Inv) + "${2}");
            res = Regex.Replace(res, @"(<object\b[^>]*\bname="")[^""]*("")", "${1}" + safeName + "${2}");
            return res;
        }

        static string PatchPlateJson(string json, SliceResult r, Settings s, string modelName)
        {
            try
            {
                using (var doc = JsonDocument.Parse(json))
                using (var ms = new MemoryStream())
                {
                    using (var w = new Utf8JsonWriter(ms))
                    {
                        w.WriteStartObject();
                        foreach (var prop in doc.RootElement.EnumerateObject())
                        {
                            if (prop.Name == "bbox_all")
                            {
                                w.WritePropertyName("bbox_all");
                                w.WriteStartArray();
                                w.WriteNumberValue(r.MinX); w.WriteNumberValue(r.MinY);
                                w.WriteNumberValue(r.MaxX); w.WriteNumberValue(r.MaxY);
                                w.WriteEndArray();
                            }
                            else if (prop.Name == "nozzle_diameter")
                            {
                                w.WriteNumber("nozzle_diameter", s.NozzleDia);
                            }
                            else if (prop.Name == "bbox_objects" && prop.Value.ValueKind == JsonValueKind.Array)
                            {
                                w.WritePropertyName("bbox_objects");
                                w.WriteStartArray();
                                int idx = 0;
                                foreach (var item in prop.Value.EnumerateArray())
                                {
                                    if (idx++ == 0 && item.ValueKind == JsonValueKind.Object)
                                    {
                                        w.WriteStartObject();
                                        foreach (var op in item.EnumerateObject())
                                        {
                                            if (op.Name == "bbox")
                                            {
                                                w.WritePropertyName("bbox");
                                                w.WriteStartArray();
                                                w.WriteNumberValue(r.MinX); w.WriteNumberValue(r.MinY);
                                                w.WriteNumberValue(r.MaxX); w.WriteNumberValue(r.MaxY);
                                                w.WriteEndArray();
                                            }
                                            else if (op.Name == "name") w.WriteString("name", modelName ?? "SeamlessSlicer");
                                            else if (op.Name == "layer_height") w.WriteNumber("layer_height", s.LayerH);
                                            else if (op.Name == "area") w.WriteNumber("area", Math.Max(1.0, (r.MaxX - r.MinX) * (r.MaxY - r.MinY)));
                                            else op.WriteTo(w);
                                        }
                                        w.WriteEndObject();
                                    }
                                }
                                w.WriteEndArray();
                            }
                            else
                            {
                                prop.WriteTo(w);
                            }
                        }
                        w.WriteEndObject();
                    }
                    return Encoding.UTF8.GetString(ms.ToArray());
                }
            }
            catch
            {
                return json;
            }
        }

        // Pure-C# RFC 1321 MD5 (browser-wasm does not support MD5 via WebCrypto)
        static readonly uint[] Md5K = new uint[64]
        {
            0xd76aa478, 0xe8c7b756, 0x242070db, 0xc1bdceee, 0xf57c0faf, 0x4787c62a, 0xa8304613, 0xfd469501,
            0x698098d8, 0x8b44f7af, 0xffff5bb1, 0x895cd7be, 0x6b901122, 0xfd987193, 0xa679438e, 0x49b40821,
            0xf61e2562, 0xc040b340, 0x265e5a51, 0xe9b6c7aa, 0xd62f105d, 0x02441453, 0xd8a1e681, 0xe7d3fbc8,
            0x21e1cde6, 0xc33707d6, 0xf4d50d87, 0x455a14ed, 0xa9e3e905, 0xfcefa3f8, 0x676f02d9, 0x8d2a4c8a,
            0xfffa3942, 0x8771f681, 0x6d9d6122, 0xfde5380c, 0xa4beea44, 0x4bdecfa9, 0xf6bb4b60, 0xbebfbc70,
            0x289b7ec6, 0xeaa127fa, 0xd4ef3085, 0x04881d05, 0xd9d4d039, 0xe6db99e5, 0x1fa27cf8, 0xc4ac5665,
            0xf4292244, 0x432aff97, 0xab9423a7, 0xfc93a039, 0x655b59c3, 0x8f0ccc92, 0xffeff47d, 0x85845dd1,
            0x6fa87e4f, 0xfe2ce6e0, 0xa3014314, 0x4e0811a1, 0xf7537e82, 0xbd3af235, 0x2ad7d2bb, 0xeb86d391
        };
        static readonly int[] Md5S = new int[16] { 7, 12, 17, 22, 5, 9, 14, 20, 4, 11, 16, 23, 6, 10, 15, 21 };

        internal static string ComputeMd5Hex(byte[] data)
        {
            int origLen = data.Length;
            int padLen = ((origLen + 8) / 64 + 1) * 64;
            byte[] buf = new byte[padLen];
            Buffer.BlockCopy(data, 0, buf, 0, origLen);
            buf[origLen] = 0x80;
            ulong bitLen = (ulong)origLen * 8UL;
            for (int i = 0; i < 8; i++) buf[padLen - 8 + i] = (byte)((bitLen >> (8 * i)) & 0xFF);

            uint a0 = 0x67452301, b0 = 0xefcdab89, c0 = 0x98badcfe, d0 = 0x10325476;
            uint[] M = new uint[16];
            for (int off = 0; off < padLen; off += 64)
            {
                for (int j = 0; j < 16; j++)
                {
                    int k = off + j * 4;
                    M[j] = (uint)(buf[k] | (buf[k + 1] << 8) | (buf[k + 2] << 16) | (buf[k + 3] << 24));
                }
                uint A = a0, B = b0, C = c0, D = d0;
                for (int i = 0; i < 64; i++)
                {
                    uint F; int g;
                    if (i < 16)      { F = (B & C) | ((~B) & D); g = i; }
                    else if (i < 32) { F = (D & B) | ((~D) & C); g = (5 * i + 1) & 15; }
                    else if (i < 48) { F = B ^ C ^ D;            g = (3 * i + 5) & 15; }
                    else             { F = C ^ (B | (~D));       g = (7 * i) & 15; }
                    F = unchecked(F + A + Md5K[i] + M[g]);
                    A = D; D = C; C = B;
                    int s = Md5S[(i >> 4) * 4 + (i & 3)];
                    B = unchecked(B + ((F << s) | (F >> (32 - s))));
                }
                a0 = unchecked(a0 + A); b0 = unchecked(b0 + B);
                c0 = unchecked(c0 + C); d0 = unchecked(d0 + D);
            }
            var sb = new StringBuilder(32);
            uint[] h = { a0, b0, c0, d0 };
            for (int i = 0; i < 4; i++)
                for (int b = 0; b < 4; b++)
                    sb.Append(((h[i] >> (8 * b)) & 0xFF).ToString("X2", Inv));
            return sb.ToString();
        }

        public static byte[] Build3mf(BambuTemplate tpl, SliceResult r, Settings s, double estPrintS, string modelName, byte[] thumbPng, byte[] thumbSmallPng)
        {
            GStats st;
            string body = WriteBambuBody(r, s, out st, tpl, estPrintS);
            string patchedHeader = PatchHeader(tpl.PrefixGcode, r, s, st);
            string patchedSuffix = PatchEndGcodeZ(tpl.SuffixGcode, tpl.TemplateMaxZ, r.Height, s.BedZ);
            string fullGcode = patchedHeader + "\n" + body + patchedSuffix;

            byte[] gcodeBytes = new UTF8Encoding(false).GetBytes(fullGcode);
            string md5Hex = ComputeMd5Hex(gcodeBytes);
            byte[] md5Bytes = Encoding.ASCII.GetBytes(md5Hex);

            using (var srcMs = new MemoryStream(tpl.ZipBytes, false))
            using (var srcZip = new ZipArchive(srcMs, ZipArchiveMode.Read))
            using (var dstMs = new MemoryStream())
            {
                using (var dstZip = new ZipArchive(dstMs, ZipArchiveMode.Create, true))
                {
                    bool wroteMd5 = false;
                    foreach (var srcEntry in srcZip.Entries)
                    {
                        string name = srcEntry.FullName;
                        var dstEntry = dstZip.CreateEntry(name, CompressionLevel.Optimal);

                        if (string.Equals(name, tpl.PlateGcodeEntry, StringComparison.OrdinalIgnoreCase))
                        {
                            using (var os = dstEntry.Open()) os.Write(gcodeBytes, 0, gcodeBytes.Length);
                        }
                        else if (string.Equals(name, tpl.PlateMd5Entry, StringComparison.OrdinalIgnoreCase))
                        {
                            using (var os = dstEntry.Open()) os.Write(md5Bytes, 0, md5Bytes.Length);
                            wroteMd5 = true;
                        }
                        else if (string.Equals(name, "Metadata/slice_info.config", StringComparison.OrdinalIgnoreCase))
                        {
                            string xml;
                            using (var sr = new StreamReader(srcEntry.Open(), Encoding.UTF8)) xml = sr.ReadToEnd();
                            string patched = PatchSliceInfoXml(xml, (int)Math.Round(st.TimeS), st.Grams, st.FilM, modelName);
                            byte[] b = new UTF8Encoding(false).GetBytes(patched);
                            using (var os = dstEntry.Open()) os.Write(b, 0, b.Length);
                        }
                        else if (string.Equals(name, tpl.PlateJsonEntry, StringComparison.OrdinalIgnoreCase))
                        {
                            string js;
                            using (var sr = new StreamReader(srcEntry.Open(), Encoding.UTF8)) js = sr.ReadToEnd();
                            string patched = PatchPlateJson(js, r, s, modelName);
                            byte[] b = new UTF8Encoding(false).GetBytes(patched);
                            using (var os = dstEntry.Open()) os.Write(b, 0, b.Length);
                        }
                        else if (thumbPng != null && thumbPng.Length > 100 &&
                                 string.Equals(name, tpl.PlatePngEntry, StringComparison.OrdinalIgnoreCase))
                        {
                            using (var os = dstEntry.Open()) os.Write(thumbPng, 0, thumbPng.Length);
                        }
                        else if (thumbSmallPng != null && thumbSmallPng.Length > 100 &&
                                 string.Equals(name, tpl.PlateSmallPngEntry, StringComparison.OrdinalIgnoreCase))
                        {
                            using (var os = dstEntry.Open()) os.Write(thumbSmallPng, 0, thumbSmallPng.Length);
                        }
                        else
                        {
                            using (var ins = srcEntry.Open())
                            using (var os = dstEntry.Open())
                                ins.CopyTo(os);
                        }
                    }

                    if (!wroteMd5)
                    {
                        var md5Entry = dstZip.CreateEntry(tpl.PlateMd5Entry, CompressionLevel.Optimal);
                        using (var os = md5Entry.Open()) os.Write(md5Bytes, 0, md5Bytes.Length);
                    }
                }
                return dstMs.ToArray();
            }
        }

        static double Dist(PP a, PP b)
        {
            double dx = a.X - b.X, dy = a.Y - b.Y;
            return Math.Sqrt(dx * dx + dy * dy);
        }
    }
}
