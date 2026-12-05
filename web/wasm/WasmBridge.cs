using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.JavaScript;
using System.Runtime.Versioning;
using System.Text;
using System.Text.Json;

namespace SeamlessSlicer.Wasm
{
    [SupportedOSPlatform("browser")]
    public static partial class SlicerBridge
    {
        static Mesh currentMesh;
        static SliceResult lastResult;
        static Settings lastSettings;
        static GStats lastStats;
        static string lastGcode;
        static GeoBytes lastGeo;
        static BambuTemplate bambuTemplate;

        [JSImport("onProgress", "progress.js")]
        internal static partial void JsOnProgress(int percent);

        static void SafeProgress(int p)
        {
            try { JsOnProgress(p); } catch { }
        }

        static string WriteJson(Action<Utf8JsonWriter> write)
        {
            using (var ms = new MemoryStream())
            {
                using (var w = new Utf8JsonWriter(ms))
                {
                    write(w);
                }
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        static string MeshInfoJson(Mesh m)
        {
            return WriteJson(w =>
            {
                w.WriteStartObject();
                w.WriteBoolean("ok", true);
                w.WriteNumber("triCount", m.TriCount);
                w.WriteNumber("minX", m.MinX);
                w.WriteNumber("minY", m.MinY);
                w.WriteNumber("minZ", m.MinZ);
                w.WriteNumber("maxX", m.MaxX);
                w.WriteNumber("maxY", m.MaxY);
                w.WriteNumber("maxZ", m.MaxZ);
                w.WriteEndObject();
            });
        }

        static string ErrorJson(string msg)
        {
            return WriteJson(w =>
            {
                w.WriteStartObject();
                w.WriteBoolean("ok", false);
                w.WriteString("error", msg ?? "Unknown error");
                w.WriteEndObject();
            });
        }

        [JSExport]
        public static string GetTranslationsJson()
        {
            return WriteJson(w =>
            {
                w.WriteStartObject();
                foreach (var kv in L10n.Entries)
                    w.WriteString(kv.Key, kv.Value);
                w.WriteEndObject();
            });
        }

        [JSExport]
        public static string GetDefaultSettingsJson()
        {
            var s = new Settings();
            return WriteJson(w =>
            {
                w.WriteStartObject();
                w.WriteNumber("Scale", s.Scale);
                w.WriteNumber("ArcRes", s.ArcRes);
                w.WriteNumber("IslandBridge", s.IslandBridge);
                w.WriteNumber("RibDepth", s.RibDepth);
                w.WriteNumber("RibSpacing", s.RibSpacing);
                w.WriteNumber("RibAngle", s.RibAngle);
                w.WriteNumber("MaxOverhang", s.MaxOverhang);
                w.WriteNumber("CornerCross", s.CornerCross);
                w.WriteNumber("AdaptRibCount", s.AdaptRibCount);
                w.WriteNumber("KissStagger", s.KissStagger);
                w.WriteNumber("KissShift", s.KissShift);
                w.WriteNumber("InnerRibs", s.InnerRibs);
                w.WriteNumber("NearGap", s.NearGap);
                w.WriteNumber("Shell", s.Shell);
                w.WriteNumber("ShellHoleCut", s.ShellHoleCut);
                w.WriteNumber("ShellGrowAngle", s.ShellGrow);
                w.WriteNumber("ShellLight", s.ShellLight);
                w.WriteNumber("ShellMinDepth", s.ShellMinDepth);
                w.WriteNumber("ShellMidLink", s.ShellMidLink);
                w.WriteNumber("LayerH", s.LayerH);
                w.WriteNumber("FirstH", s.FirstH);
                w.WriteNumber("WallW", s.LineW);
                w.WriteNumber("RibW", s.RibW);
                w.WriteNumber("Flow", s.Flow);
                w.WriteNumber("TopLayers", s.TopLayers);
                w.WriteNumber("BottomLayers", s.BottomLayers);
                w.WriteNumber("Brim", s.Brim);
                w.WriteNumber("Speed2", s.Speed);
                w.WriteNumber("RibSpeed", s.RibSpeed);
                w.WriteNumber("InfillSpeed", s.InfillSpeed);
                w.WriteNumber("FirstSpeed2", s.FirstSpeed);
                w.WriteNumber("TravelSpeed", s.TravelSpeed);
                w.WriteNumber("Accel", s.Accel);
                w.WriteNumber("MaxFlow", s.MaxFlow);
                w.WriteNumber("MinLayerTime", s.MinLayerTime);
                w.WriteNumber("Retract", s.Retract);
                w.WriteNumber("NozzleT", s.NozzleT);
                w.WriteNumber("BedT", s.BedT);
                w.WriteNumber("Fan", s.Fan);
                w.WriteNumber("NozzleDia", s.NozzleDia);
                w.WriteNumber("FilDia", s.FilDia);
                w.WriteNumber("Density", s.Density);
                w.WriteNumber("BedX", s.BedX);
                w.WriteNumber("BedY", s.BedY);
                w.WriteNumber("BedZ", s.BedZ);
                w.WriteString("StartG", s.StartG);
                w.WriteString("EndG", s.EndG);
                w.WriteEndObject();
            });
        }

        [JSExport]
        public static string LoadStl(byte[] data, bool english)
        {
            L10n.En = english;
            try
            {
                currentMesh = Mesh.Load(data);
                return MeshInfoJson(currentMesh);
            }
            catch (Exception ex)
            {
                return ErrorJson(ex.Message);
            }
        }

        [JSExport]
        public static string LoadTriangles(byte[] float32Bytes, bool english)
        {
            L10n.En = english;
            try
            {
                if (float32Bytes == null || float32Bytes.Length < 36)
                    throw new Exception(L10n.T("Die STL-Datei enthält keine Dreiecke."));
                float[] xyz = MemoryMarshal.Cast<byte, float>(float32Bytes.AsSpan()).ToArray();
                currentMesh = Mesh.FromTriangles(xyz);
                return MeshInfoJson(currentMesh);
            }
            catch (Exception ex)
            {
                return ErrorJson(ex.Message);
            }
        }

        static Settings ParseSettings(string json)
        {
            var s = new Settings();
            using (var doc = JsonDocument.Parse(json))
            {
                var r = doc.RootElement;
                double Num(string k, double def)
                {
                    if (r.TryGetProperty(k, out var el) && el.ValueKind == JsonValueKind.Number)
                        return el.GetDouble();
                    return def;
                }
                string Str(string k, string def)
                {
                    if (r.TryGetProperty(k, out var el) && el.ValueKind == JsonValueKind.String)
                        return el.GetString() ?? def;
                    return def;
                }

                s.Scale = Num("Scale", s.Scale);
                s.ArcRes = Num("ArcRes", s.ArcRes);
                s.IslandBridge = Num("IslandBridge", s.IslandBridge);
                s.RibDepth = Num("RibDepth", s.RibDepth);
                s.RibSpacing = Num("RibSpacing", s.RibSpacing);
                s.RibAngle = Num("RibAngle", s.RibAngle);
                s.MaxOverhang = Num("MaxOverhang", s.MaxOverhang);
                s.CornerCross = Num("CornerCross", s.CornerCross);
                s.AdaptRibCount = Num("AdaptRibCount", s.AdaptRibCount);
                s.KissStagger = Num("KissStagger", s.KissStagger);
                s.KissShift = Num("KissShift", s.KissShift);
                s.InnerRibs = Num("InnerRibs", s.InnerRibs);
                s.NearGap = Num("NearGap", s.NearGap);
                s.Shell = Num("Shell", s.Shell);
                s.ShellHoleCut = Num("ShellHoleCut", s.ShellHoleCut);
                s.ShellGrowAngle = Num("ShellGrowAngle", s.ShellGrowAngle);
                s.ShellLight = Num("ShellLight", s.ShellLight);
                s.ShellMinDepth = Num("ShellMinDepth", s.ShellMinDepth);
                s.ShellMidLink = Num("ShellMidLink", s.ShellMidLink);
                s.LayerH = Num("LayerH", s.LayerH);
                s.FirstH = Num("FirstH", s.FirstH);
                s.LineW = Num("WallW", s.LineW);
                s.RibW = Num("RibW", s.RibW);
                s.Flow = Num("Flow", s.Flow);
                s.TopLayers = Num("TopLayers", s.TopLayers);
                s.BottomLayers = Num("BottomLayers", s.BottomLayers);
                s.Brim = Num("Brim", s.Brim);
                s.Speed = Num("Speed2", s.Speed);
                s.RibSpeed = Num("RibSpeed", s.RibSpeed);
                s.InfillSpeed = Num("InfillSpeed", s.InfillSpeed);
                s.FirstSpeed = Num("FirstSpeed2", s.FirstSpeed);
                s.TravelSpeed = Num("TravelSpeed", s.TravelSpeed);
                s.Accel = Num("Accel", s.Accel);
                s.MaxFlow = Num("MaxFlow", s.MaxFlow);
                s.MinLayerTime = Num("MinLayerTime", s.MinLayerTime);
                s.Retract = Num("Retract", s.Retract);
                s.NozzleT = Num("NozzleT", s.NozzleT);
                s.BedT = Num("BedT", s.BedT);
                s.Fan = Num("Fan", s.Fan);
                s.NozzleDia = Num("NozzleDia", s.NozzleDia);
                s.FilDia = Num("FilDia", s.FilDia);
                s.Density = Num("Density", s.Density);
                s.BedX = Num("BedX", s.BedX);
                s.BedY = Num("BedY", s.BedY);
                s.BedZ = Num("BedZ", s.BedZ);
                s.StartG = Str("StartG", s.StartG).Replace("\r\n", "\n");
                s.EndG = Str("EndG", s.EndG).Replace("\r\n", "\n");
            }
            return s;
        }

        [JSExport]
        public static string Slice(string settingsJson, bool english)
        {
            L10n.En = english;
            if (currentMesh == null) return ErrorJson("No mesh loaded.");
            try
            {
                var s = ParseSettings(settingsJson);
                var r = Slicer.Run(currentMesh, s, SafeProgress);
                GStats st = null;
                string g = null;
                GeoBytes geo = null;

                if (r.Layers.Count > 0)
                {
                    g = GcodeWriter.Write(r, s, out st);
                    geo = PathMeshWasm.Build(r, s);
                }

                lastResult = r;
                lastSettings = s;
                lastStats = st;
                lastGcode = g;
                lastGeo = geo;

                // Brim-inclusive bounds for 2D framing (matches MainForm.PaintLayer)
                double bMinX = r.MinX, bMaxX = r.MaxX, bMinY = r.MinY, bMaxY = r.MaxY;
                if (r.Layers.Count > 0)
                {
                    foreach (var stk in r.Layers[0].Strokes)
                    {
                        foreach (var p in stk.Pts)
                        {
                            if (p.X < bMinX) bMinX = p.X;
                            if (p.X > bMaxX) bMaxX = p.X;
                            if (p.Y < bMinY) bMinY = p.Y;
                            if (p.Y > bMaxY) bMaxY = p.Y;
                        }
                    }
                }

                return WriteJson(w =>
                {
                    w.WriteStartObject();
                    w.WriteBoolean("ok", true);
                    w.WriteNumber("layerCount", r.Layers.Count);
                    w.WriteNumber("height", r.Height);
                    w.WriteNumber("minX", r.MinX);
                    w.WriteNumber("maxX", r.MaxX);
                    w.WriteNumber("minY", r.MinY);
                    w.WriteNumber("maxY", r.MaxY);
                    w.WriteNumber("bMinX", bMinX);
                    w.WriteNumber("bMaxX", bMaxX);
                    w.WriteNumber("bMinY", bMinY);
                    w.WriteNumber("bMaxY", bMaxY);
                    w.WriteNumber("ribsPerFamily", r.RibsPerFamily);
                    w.WriteBoolean("hasGcode", g != null);

                    w.WriteStartArray("warnings");
                    foreach (var wn in r.Warnings) w.WriteStringValue(wn);
                    w.WriteEndArray();

                    if (st != null)
                    {
                        w.WriteStartObject("stats");
                        w.WriteNumber("timeS", st.TimeS);
                        w.WriteNumber("printS", st.PrintS);
                        w.WriteNumber("filM", st.FilM);
                        w.WriteNumber("grams", st.Grams);
                        w.WriteStartArray("partGrams");
                        for (int i = 0; i < st.PartGrams.Length; i++) w.WriteNumberValue(st.PartGrams[i]);
                        w.WriteEndArray();
                        w.WriteEndObject();
                    }

                    if (geo != null)
                    {
                        w.WriteStartObject("mesh3d");
                        w.WriteNumber("vCount", geo.VCount);
                        w.WriteNumber("iCount", geo.ICount);
                        w.WriteNumber("segments", geo.Segments);
                        w.WriteStartArray("layerEnd");
                        for (int i = 0; i < geo.LayerEnd.Length; i++) w.WriteNumberValue(geo.LayerEnd[i]);
                        w.WriteEndArray();
                        w.WriteEndObject();
                    }
                    w.WriteEndObject();
                });
            }
            catch (Exception ex)
            {
                return ErrorJson(ex.Message);
            }
        }

        [JSExport]
        public static byte[] GetMesh3DVertices()
        {
            return lastGeo != null ? lastGeo.Vertices : Array.Empty<byte>();
        }

        [JSExport]
        public static byte[] GetMesh3DIndices()
        {
            return lastGeo != null ? lastGeo.Indices : Array.Empty<byte>();
        }

        [JSExport]
        public static string GetWarningsJson(bool english)
        {
            L10n.En = english;
            return WriteJson(w =>
            {
                w.WriteStartArray();
                if (lastResult != null)
                    foreach (var wn in lastResult.Warnings) w.WriteStringValue(wn);
                w.WriteEndArray();
            });
        }

        [JSExport]
        public static string GetGcode()
        {
            return lastGcode ?? "";
        }

        [JSExport]
        public static string LoadBambuTemplate(byte[] zipBytes)
        {
            try
            {
                var tpl = Bambu3mf.ParseTemplate(zipBytes);
                bambuTemplate = tpl;
                return WriteJson(w =>
                {
                    w.WriteStartObject();
                    w.WriteBoolean("ok", true);
                    w.WriteString("printerName", tpl.PrinterName);
                    w.WriteNumber("plateIndex", tpl.PlateIndex);
                    w.WriteNumber("bedX", tpl.BedX);
                    w.WriteNumber("bedY", tpl.BedY);
                    w.WriteNumber("bedZ", tpl.BedZ);
                    w.WriteNumber("nozzleDia", tpl.NozzleDia);
                    w.WriteNumber("filDia", tpl.FilDia);
                    w.WriteNumber("density", tpl.Density);
                    w.WriteNumber("nozzleT", tpl.NozzleT);
                    w.WriteNumber("bedT", tpl.BedT);
                    w.WriteNumber("templateMaxZ", tpl.TemplateMaxZ);
                    w.WriteEndObject();
                });
            }
            catch (Exception ex)
            {
                return ErrorJson(ex.Message);
            }
        }

        [JSExport]
        public static void ClearBambuTemplate()
        {
            bambuTemplate = null;
        }

        [JSExport]
        public static string GetBambuPrintersJson()
        {
            return WriteJson(w =>
            {
                w.WriteStartArray();
                foreach (var p in BambuProfiles.All)
                {
                    w.WriteStartObject();
                    w.WriteString("id", p.Id);
                    w.WriteString("model", p.Model);
                    w.WriteString("shortName", p.ShortName);
                    w.WriteNumber("bedX", p.BedX);
                    w.WriteNumber("bedY", p.BedY);
                    w.WriteNumber("bedZ", p.BedZ);
                    w.WriteString("nozzleType", p.NozzleType);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            });
        }

        [JSExport]
        public static byte[] ExportBambuPreset3mf(string printerId, string plateId, string material, string modelName, byte[] thumbPng, byte[] thumbSmallPng)
        {
            if (lastResult == null || lastSettings == null || lastResult.Layers.Count == 0)
                return Array.Empty<byte>();
            double estPrintS = lastStats != null ? lastStats.PrintS : 0;
            return BambuPresetBuilder.BuildFromPreset(printerId, plateId, material, lastResult, lastSettings, estPrintS, modelName, thumbPng, thumbSmallPng);
        }

        [JSExport]
        public static byte[] ExportBambu3mf(string modelName, byte[] thumbPng, byte[] thumbSmallPng)
        {
            if (bambuTemplate == null || lastResult == null || lastSettings == null || lastResult.Layers.Count == 0)
                return Array.Empty<byte>();
            double estPrintS = lastStats != null ? lastStats.PrintS : 0;
            return Bambu3mf.Build3mf(bambuTemplate, lastResult, lastSettings, estPrintS, modelName, thumbPng, thumbSmallPng);
        }

        static void WritePoly(Utf8JsonWriter w, List<V2> poly)
        {
            w.WriteStartArray();
            if (poly != null)
            {
                for (int i = 0; i < poly.Count; i++)
                {
                    var p = poly[i];
                    if (double.IsNaN(p.X) || double.IsNaN(p.Y))
                    {
                        w.WriteNullValue();
                        w.WriteNullValue();
                    }
                    else
                    {
                        w.WriteNumberValue(Math.Round(p.X, 4));
                        w.WriteNumberValue(Math.Round(p.Y, 4));
                    }
                }
            }
            w.WriteEndArray();
        }

        [JSExport]
        public static string GetLayer2DJson(int index)
        {
            if (lastResult == null || index < 0 || index >= lastResult.Layers.Count)
                return "{}";
            var L = lastResult.Layers[index];
            return WriteJson(w =>
            {
                w.WriteStartObject();
                w.WriteNumber("z0", L.Z0);
                w.WriteNumber("z1", L.Z1);
                w.WriteBoolean("spiral", L.Spiral);
                w.WriteNumber("ribs", L.Ribs);

                w.WritePropertyName("outline");
                WritePoly(w, L.Outline);

                w.WriteStartArray("holes");
                foreach (var h in L.Holes) WritePoly(w, h);
                foreach (var isl in L.IslandOutlines) WritePoly(w, isl);
                w.WriteEndArray();

                w.WritePropertyName("guide");
                WritePoly(w, L.Guide);

                w.WriteStartArray("strokes");
                foreach (var st in L.Strokes)
                {
                    w.WriteStartObject();
                    w.WriteStartArray("xy");
                    for (int i = 0; i < st.Pts.Count; i++)
                    {
                        w.WriteNumberValue(Math.Round(st.Pts[i].X, 4));
                        w.WriteNumberValue(Math.Round(st.Pts[i].Y, 4));
                    }
                    w.WriteEndArray();
                    w.WriteStartArray("k");
                    for (int i = 0; i < st.Pts.Count; i++) w.WriteNumberValue(st.Pts[i].Kind);
                    w.WriteEndArray();
                    w.WriteStartArray("t");
                    for (int i = 0; i < st.Pts.Count; i++) w.WriteNumberValue(Math.Round(st.Pts[i].Thin, 3));
                    w.WriteEndArray();
                    w.WriteStartArray("fd");
                    for (int i = 0; i < st.Pts.Count; i++) w.WriteNumberValue(st.Pts[i].Fade ? 1 : 0);
                    w.WriteEndArray();
                    w.WriteEndObject();
                }
                w.WriteEndArray();
                w.WriteEndObject();
            });
        }
    }
}
