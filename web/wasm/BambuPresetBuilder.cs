// Built-in Bambu Lab .gcode.3mf Builder & Official Profile Expression Evaluator
// Generates complete, Bambu-Studio-ready .gcode.3mf packages directly from official Bambu machine profiles
// without requiring any user-supplied template file.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace SeamlessSlicer.Wasm
{
    internal static class BambuPresetBuilder
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static string F2(double v) => v.ToString("0.##", Inv);
        static string F3(double v) => v.ToString("0.###", Inv);
        static string F4(double v) => Math.Abs(v - Math.Round(v)) < 1e-6
            ? ((long)Math.Round(v)).ToString(Inv)
            : v.ToString("0.####", Inv);

        // Valid 1x1 light-gray PNG fallback if WebGL thumbnails are unavailable
        static readonly byte[] FallbackPng = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGN48+YNAARLAj4x5p3wAAAAAElFTkSuQmCC");

        internal struct MaterialSpec
        {
            public string Type;
            public double FlushTemp;
            public double MaxFlow;
            public double FlushFlow;
            public double VitrTemp;
            public double ChamberTemp;
            public double RangeHigh;
            public double RangeLow;
            public double Density;
        }

        internal static MaterialSpec GetMaterial(string mat)
        {
            switch ((mat ?? "PLA").Trim().ToUpperInvariant())
            {
                case "LW-PLA":
                case "LWPLA":
                case "PLA-AERO":
                    return new MaterialSpec { Type = "PLA", FlushTemp = 240, MaxFlow = 12, FlushFlow = 10, VitrTemp = 55, ChamberTemp = 0, RangeHigh = 260, RangeLow = 210, Density = 1.24 };
                case "PETG":
                    return new MaterialSpec { Type = "PETG", FlushTemp = 255, MaxFlow = 13, FlushFlow = 12, VitrTemp = 70, ChamberTemp = 0, RangeHigh = 270, RangeLow = 220, Density = 1.27 };
                case "ABS":
                    return new MaterialSpec { Type = "ABS", FlushTemp = 270, MaxFlow = 16, FlushFlow = 14, VitrTemp = 100, ChamberTemp = 50, RangeHigh = 280, RangeLow = 240, Density = 1.04 };
                case "ASA":
                    return new MaterialSpec { Type = "ASA", FlushTemp = 270, MaxFlow = 16, FlushFlow = 14, VitrTemp = 100, ChamberTemp = 50, RangeHigh = 280, RangeLow = 240, Density = 1.07 };
                case "TPU":
                    return new MaterialSpec { Type = "TPU", FlushTemp = 230, MaxFlow = 4, FlushFlow = 3.5, VitrTemp = 45, ChamberTemp = 0, RangeHigh = 240, RangeLow = 200, Density = 1.21 };
                default:
                    return new MaterialSpec { Type = "PLA", FlushTemp = 220, MaxFlow = 21, FlushFlow = 18, VitrTemp = 55, ChamberTemp = 0, RangeHigh = 240, RangeLow = 190, Density = 1.24 };
            }
        }

        internal static void GetPlateNames(string plateId, out string currBedType, out string jsonBedType)
        {
            switch ((plateId ?? "textured_pei").Trim().ToLowerInvariant())
            {
                case "smooth_pei":
                case "hot_plate":
                case "high_temp":
                    currBedType = "High Temp Plate";
                    jsonBedType = "hot_plate";
                    break;
                case "cool_plate":
                case "supertack":
                    currBedType = "Cool Plate";
                    jsonBedType = "cool_plate";
                    break;
                case "eng_plate":
                case "engineering":
                    currBedType = "Engineering Plate";
                    jsonBedType = "eng_plate";
                    break;
                default:
                    currBedType = "Textured PEI Plate";
                    jsonBedType = "textured_plate";
                    break;
            }
        }

        // ---- Value & Recursive-Descent Expression Evaluator for BambuStudio G-Code Templates ----
        private struct Val
        {
            public bool IsStr;
            public double Num;
            public string Str;

            public static Val OfNum(double d) => new Val { IsStr = false, Num = d };
            public static Val OfBool(bool b) => new Val { IsStr = false, Num = b ? 1.0 : 0.0 };
            public static Val OfStr(string s) => new Val { IsStr = true, Str = s ?? "" };
            public bool Truthy => IsStr ? !string.IsNullOrEmpty(Str) : Math.Abs(Num) > 1e-12;
            public string Format() => IsStr ? Str : F4(Num);
        }

        private sealed class EvalContext
        {
            public Dictionary<string, Val> Vars = new Dictionary<string, Val>(StringComparer.Ordinal);
            public Dictionary<string, Func<int, Val>> Arrays = new Dictionary<string, Func<int, Val>>(StringComparer.Ordinal);

            public Val Lookup(string name, int? idx)
            {
                if (idx.HasValue && Arrays.TryGetValue(name, out var fn))
                    return fn(idx.Value);
                if (Vars.TryGetValue(name, out var v))
                    return v;
                if (Arrays.TryGetValue(name, out var fn0))
                    return fn0(0);
                return Val.OfNum(0);
            }
        }

        private sealed class ExprParser
        {
            readonly string _s;
            readonly EvalContext _ctx;
            int _p;

            public ExprParser(string s, EvalContext ctx) { _s = s; _ctx = ctx; _p = 0; }

            void SkipWs()
            {
                while (_p < _s.Length && char.IsWhiteSpace(_s[_p])) _p++;
            }

            bool Match(string tok)
            {
                SkipWs();
                if (_p + tok.Length <= _s.Length && string.Compare(_s, _p, tok, 0, tok.Length, StringComparison.Ordinal) == 0)
                {
                    _p += tok.Length;
                    return true;
                }
                return false;
            }

            public Val Parse() => ParseTernary();

            Val ParseTernary()
            {
                Val c = ParseOr();
                if (Match("?"))
                {
                    Val t = ParseTernary();
                    Match(":");
                    Val f = ParseTernary();
                    return c.Truthy ? t : f;
                }
                return c;
            }

            Val ParseOr()
            {
                Val left = ParseAnd();
                while (Match("||"))
                {
                    Val right = ParseAnd();
                    left = Val.OfBool(left.Truthy || right.Truthy);
                }
                return left;
            }

            Val ParseAnd()
            {
                Val left = ParseEq();
                while (Match("&&"))
                {
                    Val right = ParseEq();
                    left = Val.OfBool(left.Truthy && right.Truthy);
                }
                return left;
            }

            Val ParseEq()
            {
                Val left = ParseRel();
                while (true)
                {
                    if (Match("=="))
                    {
                        Val right = ParseRel();
                        bool eq = (left.IsStr || right.IsStr)
                            ? string.Equals(left.Format(), right.Format(), StringComparison.Ordinal)
                            : Math.Abs(left.Num - right.Num) < 1e-9;
                        left = Val.OfBool(eq);
                    }
                    else if (Match("!="))
                    {
                        Val right = ParseRel();
                        bool eq = (left.IsStr || right.IsStr)
                            ? string.Equals(left.Format(), right.Format(), StringComparison.Ordinal)
                            : Math.Abs(left.Num - right.Num) < 1e-9;
                        left = Val.OfBool(!eq);
                    }
                    else break;
                }
                return left;
            }

            Val ParseRel()
            {
                Val left = ParseAdd();
                while (true)
                {
                    if (Match("<=")) { Val r = ParseAdd(); left = Val.OfBool(left.Num <= r.Num + 1e-9); }
                    else if (Match(">=")) { Val r = ParseAdd(); left = Val.OfBool(left.Num >= r.Num - 1e-9); }
                    else if (Match("<")) { Val r = ParseAdd(); left = Val.OfBool(left.Num < r.Num - 1e-9); }
                    else if (Match(">")) { Val r = ParseAdd(); left = Val.OfBool(left.Num > r.Num + 1e-9); }
                    else break;
                }
                return left;
            }

            Val ParseAdd()
            {
                Val left = ParseMul();
                while (true)
                {
                    SkipWs();
                    if (_p < _s.Length && _s[_p] == '+') { _p++; Val r = ParseMul(); left = Val.OfNum(left.Num + r.Num); }
                    else if (_p < _s.Length && _s[_p] == '-') { _p++; Val r = ParseMul(); left = Val.OfNum(left.Num - r.Num); }
                    else break;
                }
                return left;
            }

            Val ParseMul()
            {
                Val left = ParseUnary();
                while (true)
                {
                    SkipWs();
                    if (_p < _s.Length && _s[_p] == '*') { _p++; Val r = ParseUnary(); left = Val.OfNum(left.Num * r.Num); }
                    else if (_p < _s.Length && _s[_p] == '/')
                    {
                        _p++; Val r = ParseUnary();
                        left = Val.OfNum(Math.Abs(r.Num) < 1e-12 ? 0.0 : left.Num / r.Num);
                    }
                    else if (_p < _s.Length && _s[_p] == '%')
                    {
                        _p++; Val r = ParseUnary();
                        left = Val.OfNum(Math.Abs(r.Num) < 1e-12 ? 0.0 : ((long)Math.Round(left.Num)) % ((long)Math.Round(r.Num)));
                    }
                    else break;
                }
                return left;
            }

            Val ParseUnary()
            {
                SkipWs();
                if (_p < _s.Length && _s[_p] == '!') { _p++; return Val.OfBool(!ParseUnary().Truthy); }
                if (_p < _s.Length && _s[_p] == '-') { _p++; return Val.OfNum(-ParseUnary().Num); }
                if (_p < _s.Length && _s[_p] == '+') { _p++; return Val.OfNum(ParseUnary().Num); }
                return ParsePrimary();
            }

            Val ParsePrimary()
            {
                SkipWs();
                if (_p >= _s.Length) return Val.OfNum(0);

                char c = _s[_p];
                if (c == '(')
                {
                    _p++;
                    Val inner = ParseTernary();
                    Match(")");
                    return inner;
                }
                if (c == '"')
                {
                    _p++;
                    var sb = new StringBuilder();
                    while (_p < _s.Length && _s[_p] != '"')
                    {
                        if (_s[_p] == '\\' && _p + 1 < _s.Length) { _p++; sb.Append(_s[_p++]); }
                        else sb.Append(_s[_p++]);
                    }
                    if (_p < _s.Length) _p++;
                    return Val.OfStr(sb.ToString());
                }
                if (char.IsDigit(c) || c == '.')
                {
                    int start = _p;
                    while (_p < _s.Length && (char.IsDigit(_s[_p]) || _s[_p] == '.')) _p++;
                    double.TryParse(_s.Substring(start, _p - start), NumberStyles.Float, Inv, out double d);
                    return Val.OfNum(d);
                }
                if (char.IsLetter(c) || c == '_')
                {
                    int start = _p;
                    while (_p < _s.Length && (char.IsLetterOrDigit(_s[_p]) || _s[_p] == '_')) _p++;
                    string id = _s.Substring(start, _p - start);

                    // Function call: max(a, b) / min(a, b)
                    if (Match("("))
                    {
                        Val a = ParseTernary();
                        Val b = Match(",") ? ParseTernary() : a;
                        Match(")");
                        if (id == "max") return Val.OfNum(Math.Max(a.Num, b.Num));
                        if (id == "min") return Val.OfNum(Math.Min(a.Num, b.Num));
                        return a;
                    }

                    // Optional array subscript: id[expr]
                    int? idx = null;
                    if (Match("["))
                    {
                        Val iv = ParseTernary();
                        Match("]");
                        idx = (int)Math.Round(iv.Num);
                    }
                    return _ctx.Lookup(id, idx);
                }
                _p++;
                return Val.OfNum(0);
            }
        }

        private struct IfFrame
        {
            public bool ParentActive;
            public bool BranchTaken;
            public bool ThisActive;
        }

        static string EvalTemplate(string tpl, EvalContext ctx)
        {
            var sb = new StringBuilder(tpl.Length + 512);
            var stack = new Stack<IfFrame>();
            bool Active() => stack.Count == 0 || stack.Peek().ThisActive;

            int i = 0, n = tpl.Length;
            while (i < n)
            {
                char c = tpl[i];
                if (c == '{')
                {
                    int close = tpl.IndexOf('}', i + 1);
                    if (close > i)
                    {
                        string inner = tpl.Substring(i + 1, close - i - 1).Trim();
                        i = close + 1;

                        bool isIf = inner.StartsWith("if", StringComparison.Ordinal) &&
                                    inner.Length > 2 && (char.IsWhiteSpace(inner[2]) || inner[2] == '(');
                        bool isElsif = inner.StartsWith("elsif", StringComparison.Ordinal) &&
                                       inner.Length > 5 && (char.IsWhiteSpace(inner[5]) || inner[5] == '(');
                        bool isElse = inner == "else";
                        bool isEndif = inner == "endif";

                        if (isIf)
                        {
                            bool pa = Active();
                            bool cond = pa && new ExprParser(inner.Substring(2), ctx).Parse().Truthy;
                            stack.Push(new IfFrame { ParentActive = pa, BranchTaken = cond, ThisActive = pa && cond });
                            if (i < n && tpl[i] == '\n') i++;
                        }
                        else if (isElsif)
                        {
                            if (stack.Count > 0)
                            {
                                var f = stack.Pop();
                                bool cond = f.ParentActive && !f.BranchTaken && new ExprParser(inner.Substring(5), ctx).Parse().Truthy;
                                f.ThisActive = cond;
                                if (cond) f.BranchTaken = true;
                                stack.Push(f);
                            }
                            if (i < n && tpl[i] == '\n') i++;
                        }
                        else if (isElse)
                        {
                            if (stack.Count > 0)
                            {
                                var f = stack.Pop();
                                f.ThisActive = f.ParentActive && !f.BranchTaken;
                                f.BranchTaken = true;
                                stack.Push(f);
                            }
                            if (i < n && tpl[i] == '\n') i++;
                        }
                        else if (isEndif)
                        {
                            if (stack.Count > 0) stack.Pop();
                            // If nothing else except whitespace before newline, consume trailing newline to avoid extra blank lines
                            if (i < n && tpl[i] == '\n') i++;
                        }
                        else if (Active())
                        {
                            Val val = new ExprParser(inner, ctx).Parse();
                            sb.Append(val.Format());
                        }
                        continue;
                    }
                }
                else if (c == '[')
                {
                    int close = tpl.IndexOf(']', i + 1);
                    if (close > i && close - i < 64)
                    {
                        string key = tpl.Substring(i + 1, close - i - 1).Trim();
                        bool validId = key.Length > 0;
                        for (int k = 0; k < key.Length && validId; k++)
                            if (!char.IsLetterOrDigit(key[k]) && key[k] != '_') validId = false;
                        if (validId && (ctx.Vars.ContainsKey(key) || ctx.Arrays.ContainsKey(key)))
                        {
                            i = close + 1;
                            if (Active()) sb.Append(ctx.Lookup(key, null).Format());
                            continue;
                        }
                    }
                }

                if (Active()) sb.Append(c);
                i++;
            }

            // Collapse excessive consecutive empty lines
            string res = sb.ToString();
            while (res.Contains("\n\n\n")) res = res.Replace("\n\n\n", "\n\n");
            return res;
        }

        static EvalContext BuildContext(BambuPrinterProfile prof, string currBedType, MaterialSpec mat, SliceResult r, Settings s)
        {
            var ctx = new EvalContext();
            double flushTemp = Math.Max(mat.FlushTemp, s.NozzleT);
            double highTemp = Math.Max(mat.RangeHigh, s.NozzleT);
            double maxVol = s.MaxFlow > 0 ? s.MaxFlow : mat.MaxFlow;
            double flushVol = Math.Min(maxVol, mat.FlushFlow);
            double outerVol = Math.Max(2.0, Math.Min(maxVol, s.Speed * s.LineW * s.LayerH));
            double chamberT = prof.HasChamberHeater ? mat.ChamberTemp : 0.0;
            double defAccel = s.Accel > 0 ? s.Accel : 10000.0;
            double wallAccel = s.Accel > 0 ? s.Accel : 5000.0;

            double minX = Math.Max(5.0, Math.Min(prof.BedX - 25.0, r.MinX));
            double minY = Math.Max(5.0, Math.Min(prof.BedY - 25.0, r.MinY));
            double sizeX = Math.Max(20.0, Math.Min(prof.BedX - 5.0 - minX, r.MaxX - r.MinX));
            double sizeY = Math.Max(20.0, Math.Min(prof.BedY - 5.0 - minY, r.MaxY - r.MinY));
            double centerY = Math.Max(10.0, Math.Min(prof.BedY - 10.0, (r.MinY + r.MaxY) * 0.5));

            // Scalar variables
            ctx.Vars["initial_extruder"] = Val.OfNum(0);
            ctx.Vars["current_extruder"] = Val.OfNum(0);
            ctx.Vars["initial_no_support_extruder"] = Val.OfNum(0);
            ctx.Vars["initial_filament_id"] = Val.OfNum(0);
            ctx.Vars["initial_no_support_filament_id"] = Val.OfNum(0);
            ctx.Vars["initial_nozzle_id"] = Val.OfNum(0);
            ctx.Vars["initial_no_support_nozzle_id"] = Val.OfNum(0);
            ctx.Vars["initial_no_support_hotend"] = Val.OfNum(0);
            ctx.Vars["bed_temperature_initial_layer_single"] = Val.OfNum(s.BedT);
            ctx.Vars["nozzle_temperature_initial_layer"] = Val.OfNum(s.NozzleT);
            ctx.Vars["nozzle_temperature"] = Val.OfNum(s.NozzleT);
            ctx.Vars["nozzle_diameter"] = Val.OfNum(s.NozzleDia);
            ctx.Vars["curr_bed_type"] = Val.OfStr(currBedType);
            ctx.Vars["outer_wall_volumetric_speed"] = Val.OfNum(outerVol);
            ctx.Vars["default_acceleration"] = Val.OfNum(defAccel);
            ctx.Vars["outer_wall_acceleration"] = Val.OfNum(wallAccel);
            ctx.Vars["overall_chamber_temperature"] = Val.OfNum(chamberT);
            ctx.Vars["min_vitrification_temperature"] = Val.OfNum(mat.VitrTemp);
            ctx.Vars["max_layer_z"] = Val.OfNum(r.Height);
            ctx.Vars["max_print_z"] = Val.OfNum(r.Height);
            ctx.Vars["spiral_mode"] = Val.OfBool(true);
            ctx.Vars["print_sequence"] = Val.OfStr("by layer");
            ctx.Vars["scan_first_layer"] = Val.OfBool(false);
            ctx.Vars["is_all_bbl_filament"] = Val.OfBool(true);
            ctx.Vars["cooling_filter_enabled"] = Val.OfBool(false);
            ctx.Vars["hold_chamber_temp_for_flat_print"] = Val.OfBool(false);
            ctx.Vars["long_retraction_when_ec"] = Val.OfBool(false);
            ctx.Vars["enable_prime_tower"] = Val.OfBool(false);
            ctx.Vars["retraction_distance_when_ec"] = Val.OfNum(0);
            ctx.Vars["has_tpu_in_first_layer"] = Val.OfBool(mat.Type == "TPU");

            // Indexed array variables
            ctx.Arrays["filament_type"] = _ => Val.OfStr(mat.Type);
            ctx.Arrays["filament_ids"] = _ => Val.OfStr("GFL99");
            ctx.Arrays["filament_diameter"] = _ => Val.OfNum(s.FilDia);
            ctx.Arrays["fins_extrude_safe_temp"] = _ => Val.OfNum(0);
            ctx.Arrays["bed_temperature"] = _ => Val.OfNum(s.BedT);
            ctx.Arrays["bed_temperature_initial_layer"] = _ => Val.OfNum(s.BedT);
            ctx.Arrays["nozzle_temperature"] = _ => Val.OfNum(s.NozzleT);
            ctx.Arrays["nozzle_temperature_initial_layer"] = _ => Val.OfNum(s.NozzleT);
            ctx.Arrays["first_layer_temperature"] = _ => Val.OfNum(s.NozzleT);
            ctx.Arrays["nozzle_temperature_range_high"] = _ => Val.OfNum(highTemp);
            ctx.Arrays["nozzle_temperature_range_low"] = _ => Val.OfNum(mat.RangeLow);
            ctx.Arrays["flush_temperatures"] = _ => Val.OfNum(flushTemp);
            ctx.Arrays["filament_max_volumetric_speed"] = _ => Val.OfNum(maxVol);
            ctx.Arrays["flush_volumetric_speeds"] = _ => Val.OfNum(flushVol);
            ctx.Arrays["retraction_length"] = _ => Val.OfNum(s.Retract);
            ctx.Arrays["retraction_distances_when_cut"] = _ => Val.OfNum(18.0);
            ctx.Arrays["nozzle_diameter"] = _ => Val.OfNum(s.NozzleDia);
            ctx.Arrays["nozzle_diameter_at_nozzle_id"] = _ => Val.OfNum(s.NozzleDia);
            ctx.Arrays["filament_map"] = _ => Val.OfNum(0);
            ctx.Arrays["first_non_support_filaments"] = idx => Val.OfNum(idx == 0 ? 0 : -1);
            ctx.Arrays["first_filaments"] = idx => Val.OfNum(idx == 0 ? 0 : -1);
            ctx.Arrays["first_layer_print_min"] = idx => Val.OfNum(idx == 0 ? minX : minY);
            ctx.Arrays["first_layer_print_size"] = idx => Val.OfNum(idx == 0 ? sizeX : sizeY);
            ctx.Arrays["first_layer_center_no_wipe_tower"] = idx => Val.OfNum(idx == 0 ? (minX + sizeX * 0.5) : centerY);

            return ctx;
        }

        static string XmlEsc(string s) => (s ?? "SeamlessSlicer")
            .Replace("&", "&amp;").Replace("\"", "&quot;").Replace("<", "&lt;").Replace(">", "&gt;");

        static string BuildContentTypesXml() =>
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
            "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">\n" +
            " <Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>\n" +
            " <Default Extension=\"model\" ContentType=\"application/vnd.ms-package.3dmanufacturing-3dmodel+xml\"/>\n" +
            " <Default Extension=\"png\" ContentType=\"image/png\"/>\n" +
            " <Default Extension=\"gcode\" ContentType=\"text/x.gcode\"/>\n" +
            "</Types>";

        static string BuildRootRelsXml() =>
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">\n" +
            " <Relationship Target=\"/3D/3dmodel.model\" Id=\"rel-1\" Type=\"http://schemas.microsoft.com/3dmanufacturing/2013/01/3dmodel\"/>\n" +
            " <Relationship Target=\"/Metadata/plate_1.png\" Id=\"rel-2\" Type=\"http://schemas.openxmlformats.org/package/2006/relationships/metadata/thumbnail\"/>\n" +
            " <Relationship Target=\"/Metadata/plate_1.png\" Id=\"rel-4\" Type=\"http://schemas.bambulab.com/package/2021/cover-thumbnail-middle\"/>\n" +
            " <Relationship Target=\"/Metadata/plate_1_small.png\" Id=\"rel-5\" Type=\"http://schemas.bambulab.com/package/2021/cover-thumbnail-small\"/>\n" +
            "</Relationships>";

        static string BuildModelRelsXml() =>
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">\n" +
            " <Relationship Target=\"/3D/Objects/model_1.model\" Id=\"rel-1\" Type=\"http://schemas.microsoft.com/3dmanufacturing/2013/01/3dmodel\"/>\n" +
            "</Relationships>";

        static string BuildModelSettingsRelsXml() =>
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">\n" +
            " <Relationship Target=\"/Metadata/plate_1.gcode\" Id=\"rel-1\" Type=\"http://schemas.bambulab.com/package/2021/gcode\"/>\n" +
            "</Relationships>";

        static string BuildRootModelXml(SliceResult r)
        {
            double cx = (r.MinX + r.MaxX) * 0.5;
            double cy = (r.MinY + r.MaxY) * 0.5;
            double cz = Math.Max(0.5, r.Height * 0.5);
            return
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
                "<model unit=\"millimeter\" xml:lang=\"en-US\" xmlns=\"http://schemas.microsoft.com/3dmanufacturing/core/2015/02\" xmlns:slic3rpe=\"http://schemas.slic3r.org/3mf/2017/06\" xmlns:p=\"http://schemas.microsoft.com/3dmanufacturing/production/2015/06\" requiredextensions=\"p\">\n" +
                " <metadata name=\"Application\">BambuStudio-01.07.07.89</metadata>\n" +
                " <metadata name=\"BambuStudio:3mfVersion\">1</metadata>\n" +
                " <metadata name=\"Title\">SeamlessSlicer</metadata>\n" +
                " <resources>\n" +
                "  <object id=\"2\" p:UUID=\"00000001-61cb-4c03-9d28-80fed5dfa1dc\" type=\"model\">\n" +
                "   <components>\n" +
                "    <component p:path=\"/3D/Objects/model_1.model\" objectid=\"1\" p:UUID=\"00000001-b206-40ff-9872-83e8017abed1\" transform=\"1 0 0 0 1 0 0 0 1 0 0 0\"/>\n" +
                "   </components>\n" +
                "  </object>\n" +
                " </resources>\n" +
                " <build p:UUID=\"2c7c17d8-22b5-4d84-8835-1976022ea369\">\n" +
                string.Format(Inv, "  <item objectid=\"2\" p:UUID=\"00000002-b1ec-4553-aec9-835e5b724bb4\" transform=\"1 0 0 0 1 0 0 0 1 {0} {1} {2}\" printable=\"1\"/>\n", F3(cx), F3(cy), F3(cz)) +
                " </build>\n" +
                "</model>";
        }

        static string BuildBBoxObjectModelXml(SliceResult r)
        {
            double hx = Math.Max(0.5, (r.MaxX - r.MinX) * 0.5);
            double hy = Math.Max(0.5, (r.MaxY - r.MinY) * 0.5);
            double hz = Math.Max(0.5, r.Height * 0.5);
            return
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
                "<model unit=\"millimeter\" xml:lang=\"en-US\" xmlns=\"http://schemas.microsoft.com/3dmanufacturing/core/2015/02\" xmlns:p=\"http://schemas.microsoft.com/3dmanufacturing/production/2015/06\" requiredextensions=\"p\">\n" +
                " <resources>\n" +
                "  <object id=\"1\" p:UUID=\"00000001-81cb-4c03-9d28-80fed5dfa1dc\" type=\"model\">\n" +
                "   <mesh>\n" +
                "    <vertices>\n" +
                string.Format(Inv, "     <vertex x=\"{0}\" y=\"{1}\" z=\"{2}\"/>\n", F3(-hx), F3(-hy), F3(-hz)) +
                string.Format(Inv, "     <vertex x=\"{0}\" y=\"{1}\" z=\"{2}\"/>\n", F3( hx), F3(-hy), F3(-hz)) +
                string.Format(Inv, "     <vertex x=\"{0}\" y=\"{1}\" z=\"{2}\"/>\n", F3( hx), F3( hy), F3(-hz)) +
                string.Format(Inv, "     <vertex x=\"{0}\" y=\"{1}\" z=\"{2}\"/>\n", F3(-hx), F3( hy), F3(-hz)) +
                string.Format(Inv, "     <vertex x=\"{0}\" y=\"{1}\" z=\"{2}\"/>\n", F3(-hx), F3(-hy), F3( hz)) +
                string.Format(Inv, "     <vertex x=\"{0}\" y=\"{1}\" z=\"{2}\"/>\n", F3( hx), F3(-hy), F3( hz)) +
                string.Format(Inv, "     <vertex x=\"{0}\" y=\"{1}\" z=\"{2}\"/>\n", F3( hx), F3( hy), F3( hz)) +
                string.Format(Inv, "     <vertex x=\"{0}\" y=\"{1}\" z=\"{2}\"/>\n", F3(-hx), F3( hy), F3( hz)) +
                "    </vertices>\n" +
                "    <triangles>\n" +
                "     <triangle v1=\"0\" v2=\"2\" v3=\"1\"/>\n" +
                "     <triangle v1=\"0\" v2=\"3\" v3=\"2\"/>\n" +
                "     <triangle v1=\"4\" v2=\"5\" v3=\"6\"/>\n" +
                "     <triangle v1=\"4\" v2=\"6\" v3=\"7\"/>\n" +
                "     <triangle v1=\"0\" v2=\"1\" v3=\"5\"/>\n" +
                "     <triangle v1=\"0\" v2=\"5\" v3=\"4\"/>\n" +
                "     <triangle v1=\"2\" v2=\"3\" v3=\"7\"/>\n" +
                "     <triangle v1=\"2\" v2=\"7\" v3=\"6\"/>\n" +
                "     <triangle v1=\"1\" v2=\"2\" v3=\"6\"/>\n" +
                "     <triangle v1=\"1\" v2=\"6\" v3=\"5\"/>\n" +
                "     <triangle v1=\"3\" v2=\"0\" v3=\"4\"/>\n" +
                "     <triangle v1=\"3\" v2=\"4\" v3=\"7\"/>\n" +
                "    </triangles>\n" +
                "   </mesh>\n" +
                "  </object>\n" +
                " </resources>\n" +
                "</model>";
        }

        static string BuildModelSettingsXml(string modelName, SliceResult r)
        {
            string safe = XmlEsc(modelName);
            double cz = Math.Max(0.5, r.Height * 0.5);
            return
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
                "<config>\n" +
                "  <object id=\"2\">\n" +
                "    <metadata key=\"name\" value=\"" + safe + "\"/>\n" +
                "    <metadata key=\"extruder\" value=\"1\"/>\n" +
                "    <part id=\"1\" subtype=\"normal_part\">\n" +
                "      <metadata key=\"name\" value=\"" + safe + "\"/>\n" +
                "      <metadata key=\"matrix\" value=\"1 0 0 0 0 1 0 0 0 0 1 0 0 0 0 1\"/>\n" +
                "      <metadata key=\"source_file\" value=\"" + safe + "\"/>\n" +
                "      <metadata key=\"source_object_id\" value=\"0\"/>\n" +
                "      <metadata key=\"source_volume_id\" value=\"0\"/>\n" +
                "      <metadata key=\"source_offset_x\" value=\"0\"/>\n" +
                "      <metadata key=\"source_offset_y\" value=\"0\"/>\n" +
                string.Format(Inv, "      <metadata key=\"source_offset_z\" value=\"{0}\"/>\n", F3(cz)) +
                "    </part>\n" +
                "  </object>\n" +
                "  <plate>\n" +
                "    <metadata key=\"plater_id\" value=\"1\"/>\n" +
                "    <metadata key=\"plater_name\" value=\"\"/>\n" +
                "    <metadata key=\"locked\" value=\"false\"/>\n" +
                "    <metadata key=\"gcode_file\" value=\"Metadata/plate_1.gcode\"/>\n" +
                "    <metadata key=\"thumbnail_file\" value=\"Metadata/plate_1.png\"/>\n" +
                "    <metadata key=\"top_file\" value=\"Metadata/top_1.png\"/>\n" +
                "    <metadata key=\"pick_file\" value=\"Metadata/pick_1.png\"/>\n" +
                "    <model_instance>\n" +
                "      <metadata key=\"object_id\" value=\"2\"/>\n" +
                "      <metadata key=\"instance_id\" value=\"0\"/>\n" +
                "      <metadata key=\"identify_id\" value=\"14\"/>\n" +
                "    </model_instance>\n" +
                "  </plate>\n" +
                "  <assemble/>\n" +
                "</config>";
        }

        static string BuildSliceInfoXml(string modelName, MaterialSpec mat, GStats st)
        {
            string safe = XmlEsc(modelName);
            int predS = Math.Max(1, (int)Math.Round(st.TimeS));
            return
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
                "<config>\n" +
                "  <header>\n" +
                "    <header_item key=\"X-BBL-Client-Type\" value=\"slicer\"/>\n" +
                "    <header_item key=\"X-BBL-Client-Version\" value=\"01.07.07.89\"/>\n" +
                "  </header>\n" +
                "  <plate>\n" +
                "    <metadata key=\"index\" value=\"1\"/>\n" +
                "    <metadata key=\"timelapse_type\" value=\"0\"/>\n" +
                "    <metadata key=\"prediction\" value=\"" + predS.ToString(Inv) + "\"/>\n" +
                "    <metadata key=\"weight\" value=\"" + st.Grams.ToString("0.00", Inv) + "\"/>\n" +
                "    <metadata key=\"outside\" value=\"false\"/>\n" +
                "    <metadata key=\"support_used\" value=\"false\"/>\n" +
                "    <metadata key=\"label_object_enabled\" value=\"true\"/>\n" +
                "    <object identify_id=\"14\" name=\"" + safe + "\" skipped=\"false\" />\n" +
                "    <filament id=\"1\" type=\"" + mat.Type + "\" color=\"#00AE42\" used_m=\"" + st.FilM.ToString("0.00", Inv) + "\" used_g=\"" + st.Grams.ToString("0.00", Inv) + "\" />\n" +
                "  </plate>\n" +
                "</config>";
        }

        static string BuildPlateJson(string modelName, string jsonBedType, SliceResult r, Settings s)
        {
            using (var ms = new MemoryStream())
            {
                using (var w = new Utf8JsonWriter(ms))
                {
                    w.WriteStartObject();
                    w.WritePropertyName("bbox_all");
                    w.WriteStartArray();
                    w.WriteNumberValue(r.MinX); w.WriteNumberValue(r.MinY);
                    w.WriteNumberValue(r.MaxX); w.WriteNumberValue(r.MaxY);
                    w.WriteEndArray();

                    w.WritePropertyName("bbox_objects");
                    w.WriteStartArray();
                    w.WriteStartObject();
                    w.WriteNumber("area", Math.Max(1.0, (r.MaxX - r.MinX) * (r.MaxY - r.MinY)));
                    w.WritePropertyName("bbox");
                    w.WriteStartArray();
                    w.WriteNumberValue(r.MinX); w.WriteNumberValue(r.MinY);
                    w.WriteNumberValue(r.MaxX); w.WriteNumberValue(r.MaxY);
                    w.WriteEndArray();
                    w.WriteNumber("id", 14);
                    w.WriteNumber("layer_height", s.LayerH);
                    w.WriteString("name", modelName ?? "SeamlessSlicer");
                    w.WriteEndObject();
                    w.WriteEndArray();

                    w.WriteString("bed_type", jsonBedType);
                    w.WritePropertyName("filament_colors"); w.WriteStartArray(); w.WriteStringValue("#00AE42"); w.WriteEndArray();
                    w.WritePropertyName("filament_ids"); w.WriteStartArray(); w.WriteNumberValue(0); w.WriteEndArray();
                    w.WriteNumber("first_extruder", 0);
                    w.WriteBoolean("is_seq_print", false);
                    w.WriteNumber("nozzle_diameter", s.NozzleDia);
                    w.WriteNumber("version", 2);
                    w.WriteEndObject();
                }
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        static string BuildProjectSettingsJson(BambuPrinterProfile prof, string currBedType, MaterialSpec mat, Settings s)
        {
            string nozStr = F2(s.NozzleDia);
            string printerSettingsId = prof.Model + " " + nozStr + " nozzle";
            string bedTStr = F2(s.BedT);
            string nozTStr = F2(s.NozzleT);

            using (var ms = new MemoryStream())
            {
                using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true }))
                {
                    w.WriteStartObject();
                    w.WriteString("from", "project");
                    w.WriteString("curr_bed_type", currBedType);
                    w.WriteString("default_acceleration", ((int)Math.Round(s.Accel > 0 ? s.Accel : 10000)).ToString(Inv));
                    w.WritePropertyName("different_settings_to_system");
                    w.WriteStartArray();
                    w.WriteStringValue(""); w.WriteStringValue(""); w.WriteStringValue("");
                    w.WriteEndArray();
                    w.WritePropertyName("bed_exclude_area");
                    w.WriteStartArray();
                    if (prof.BedExcludeArea != null)
                        foreach (var pt in prof.BedExcludeArea) w.WriteStringValue(pt);
                    w.WriteEndArray();

                    void WriteSingleArr(string key, string val)
                    {
                        w.WritePropertyName(key);
                        w.WriteStartArray();
                        w.WriteStringValue(val);
                        w.WriteEndArray();
                    }
                    void WriteNozzleArr(string key, string val)
                    {
                        w.WritePropertyName(key);
                        w.WriteStartArray();
                        int cnt = Math.Max(1, prof.ExtruderCount);
                        for (int k = 0; k < cnt; k++) w.WriteStringValue(val);
                        w.WriteEndArray();
                    }

                    WriteSingleArr("cool_plate_temp", bedTStr);
                    WriteSingleArr("cool_plate_temp_initial_layer", bedTStr);
                    WriteSingleArr("eng_plate_temp", bedTStr);
                    WriteSingleArr("eng_plate_temp_initial_layer", bedTStr);
                    WriteSingleArr("hot_plate_temp", bedTStr);
                    WriteSingleArr("hot_plate_temp_initial_layer", bedTStr);
                    WriteSingleArr("textured_plate_temp", bedTStr);
                    WriteSingleArr("textured_plate_temp_initial_layer", bedTStr);
                    WriteSingleArr("extruder_colour", "");
                    WriteSingleArr("filament_colour", "#00AE42");
                    WriteSingleArr("filament_density", F2(s.Density > 0.2 ? s.Density : mat.Density));
                    WriteSingleArr("filament_diameter", F2(s.FilDia));
                    WriteSingleArr("filament_ids", "GFL99");
                    WriteSingleArr("filament_max_volumetric_speed", F2(s.MaxFlow > 0 ? s.MaxFlow : mat.MaxFlow));
                    WriteSingleArr("filament_settings_id", "Generic " + mat.Type);
                    WriteSingleArr("filament_type", mat.Type);
                    WriteSingleArr("nozzle_temperature", nozTStr);
                    WriteSingleArr("nozzle_temperature_initial_layer", nozTStr);
                    WriteSingleArr("nozzle_temperature_range_high", F2(Math.Max(mat.RangeHigh, s.NozzleT)));
                    WriteSingleArr("nozzle_temperature_range_low", F2(mat.RangeLow));
                    WriteNozzleArr("nozzle_diameter", nozStr);
                    WriteNozzleArr("retraction_length", F2(s.Retract));

                    w.WriteString("gcode_flavor", "marlin");
                    w.WriteString("initial_layer_print_height", F2(s.FirstH));
                    w.WriteString("layer_height", F2(s.LayerH));
                    w.WriteString("line_width", F2(s.LineW));
                    w.WriteString("machine_start_gcode", prof.StartGcodeTemplate);
                    w.WriteString("machine_end_gcode", prof.EndGcodeTemplate);
                    w.WriteString("name", "project_settings");
                    w.WriteString("nozzle_type", prof.NozzleType);
                    w.WriteString("outer_wall_line_width", F2(s.LineW));
                    w.WriteString("print_sequence", "by layer");
                    w.WriteString("print_settings_id", "0.20mm Standard @BBL X1C");
                    w.WritePropertyName("printable_area");
                    w.WriteStartArray();
                    w.WriteStringValue("0x0");
                    w.WriteStringValue(F2(prof.BedX) + "x0");
                    w.WriteStringValue(F2(prof.BedX) + "x" + F2(prof.BedY));
                    w.WriteStringValue("0x" + F2(prof.BedY));
                    w.WriteEndArray();
                    w.WriteString("printable_height", F2(prof.BedZ));
                    w.WriteString("printer_model", prof.Model);
                    w.WriteString("printer_settings_id", printerSettingsId);
                    w.WriteString("printer_technology", "FFF");
                    w.WriteString("printer_variant", nozStr);
                    w.WriteString("spiral_mode", "1");
                    w.WriteString("timelapse_type", "0");
                    w.WriteString("use_relative_e_distances", "1");
                    w.WriteString("version", "01.07.07.89");
                    w.WriteString("wall_loops", "1");
                    w.WriteEndObject();
                }
                return Encoding.UTF8.GetString(ms.ToArray());
            }
        }

        static string BuildConfigCommentBlock(BambuPrinterProfile prof, string currBedType, MaterialSpec mat, Settings s)
        {
            string nozStr = F2(s.NozzleDia);
            string printerSettingsId = prof.Model + " " + nozStr + " nozzle";
            var sb = new StringBuilder(1024);
            sb.Append("; CONFIG_BLOCK_START\n");
            sb.Append("; curr_bed_type = ").Append(currBedType).Append('\n');
            sb.Append("; default_acceleration = ").Append((int)Math.Round(s.Accel > 0 ? s.Accel : 10000)).Append('\n');
            sb.Append("; filament_colour = #00AE42\n");
            sb.Append("; filament_density = ").Append(F2(s.Density > 0.2 ? s.Density : mat.Density)).Append('\n');
            sb.Append("; filament_diameter = ").Append(F2(s.FilDia)).Append('\n');
            sb.Append("; filament_type = ").Append(mat.Type).Append('\n');
            sb.Append("; gcode_flavor = marlin\n");
            sb.Append("; initial_layer_print_height = ").Append(F2(s.FirstH)).Append('\n');
            sb.Append("; layer_height = ").Append(F2(s.LayerH)).Append('\n');
            sb.Append("; nozzle_diameter = ").Append(nozStr).Append('\n');
            sb.Append("; nozzle_temperature = ").Append(F2(s.NozzleT)).Append('\n');
            sb.Append("; nozzle_temperature_initial_layer = ").Append(F2(s.NozzleT)).Append('\n');
            sb.Append("; nozzle_type = ").Append(prof.NozzleType).Append('\n');
            sb.Append("; cool_plate_temp = ").Append(F2(s.BedT)).Append('\n');
            sb.Append("; eng_plate_temp = ").Append(F2(s.BedT)).Append('\n');
            sb.Append("; hot_plate_temp = ").Append(F2(s.BedT)).Append('\n');
            sb.Append("; textured_plate_temp = ").Append(F2(s.BedT)).Append('\n');
            sb.Append("; printable_area = 0x0,").Append(F2(prof.BedX)).Append("x0,").Append(F2(prof.BedX)).Append('x').Append(F2(prof.BedY)).Append(",0x").Append(F2(prof.BedY)).Append('\n');
            sb.Append("; printable_height = ").Append(F2(prof.BedZ)).Append('\n');
            sb.Append("; printer_model = ").Append(prof.Model).Append('\n');
            sb.Append("; printer_settings_id = ").Append(printerSettingsId).Append('\n');
            sb.Append("; printer_variant = ").Append(nozStr).Append('\n');
            sb.Append("; spiral_mode = 1\n");
            sb.Append("; CONFIG_BLOCK_END\n");
            return sb.ToString();
        }

        public static byte[] BuildFromPreset(
            string printerId, string plateId, string material,
            SliceResult r, Settings s, double estPrintS, string modelName,
            byte[] thumbPng, byte[] thumbSmallPng)
        {
            var prof = BambuProfiles.Find(printerId);
            if (prof == null)
                throw new Exception("Unbekanntes Bambu-Druckerprofil: " + printerId);

            GetPlateNames(plateId, out string currBedType, out string jsonBedType);
            var mat = GetMaterial(material);
            var ctx = BuildContext(prof, currBedType, mat, r, s);

            string startGcode = EvalTemplate(prof.StartGcodeTemplate, ctx).TrimEnd();
            string endGcode = EvalTemplate(prof.EndGcodeTemplate, ctx).TrimEnd();

            // Synthetic template info matching current temps so WriteBambuBody emits clean M83 toolpaths without redundant heat waits
            var synTpl = new BambuTemplate
            {
                PrinterName = prof.Model + " " + F2(s.NozzleDia) + " nozzle",
                BedX = prof.BedX,
                BedY = prof.BedY,
                BedZ = prof.BedZ,
                NozzleDia = s.NozzleDia,
                FilDia = s.FilDia,
                Density = s.Density,
                NozzleT = s.NozzleT,
                BedT = s.BedT,
                ObjectId = "14",
            };

            GStats st;
            string body = Bambu3mf.WriteBambuBody(r, s, out st, synTpl, estPrintS);
            string printDur = Bambu3mf.FormatDurationBambu(st.PrintS);
            string totalDur = Bambu3mf.FormatDurationBambu(st.TimeS);
            int totalMin = Math.Max(1, (int)Math.Ceiling(st.TimeS / 60.0));

            var g = new StringBuilder(body.Length + startGcode.Length + endGcode.Length + 4096);
            g.Append("; HEADER_BLOCK_START\n");
            g.Append("; BambuStudio 01.07.07.89\n");
            g.Append("; generated by Seamless Slicer\n");
            g.Append("; model printing time: ").Append(printDur).Append("; total estimated time: ").Append(totalDur).Append('\n');
            g.Append("; total layer number: ").Append(r.Layers.Count).Append('\n');
            g.Append("; total filament length [mm] : ").Append((st.FilM * 1000.0).ToString("0.00", Inv)).Append('\n');
            g.Append("; total filament weight [g] : ").Append(st.Grams.ToString("0.00", Inv)).Append('\n');
            g.Append("; model label id: 14\n");
            g.Append("; HEADER_BLOCK_END\n\n");
            g.Append(BuildConfigCommentBlock(prof, currBedType, mat, s));
            g.Append("\n; EXECUTABLE_BLOCK_START\n");
            g.Append("M73 P0 R").Append(totalMin.ToString(Inv)).Append('\n');
            g.Append("; FEATURE: Custom\n");
            g.Append(startGcode).Append('\n');
            g.Append(body);
            g.Append("; close powerlost recovery\nM1003 S0\n");
            g.Append("M625\nM106 S0\nM106 P2 S0\nM981 S0 P20000 ; close spaghetti detector\n");
            g.Append("; FEATURE: Custom\n");
            g.Append(endGcode).Append('\n');
            g.Append("M73 P100 R0\n");
            g.Append("; EXECUTABLE_BLOCK_END\n");

            var utf8NoBom = new UTF8Encoding(false);
            byte[] gcodeBytes = utf8NoBom.GetBytes(g.ToString());
            string md5Hex = Bambu3mf.ComputeMd5Hex(gcodeBytes);
            byte[] md5Bytes = Encoding.ASCII.GetBytes(md5Hex);

            byte[] pngBig = (thumbPng != null && thumbPng.Length > 100) ? thumbPng : FallbackPng;
            byte[] pngSmall = (thumbSmallPng != null && thumbSmallPng.Length > 100) ? thumbSmallPng : pngBig;

            using (var ms = new MemoryStream())
            {
                using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, true))
                {
                    void AddText(string path, string text)
                    {
                        var e = zip.CreateEntry(path, CompressionLevel.Optimal);
                        byte[] b = utf8NoBom.GetBytes(text);
                        using (var os = e.Open()) os.Write(b, 0, b.Length);
                    }
                    void AddBytes(string path, byte[] data)
                    {
                        var e = zip.CreateEntry(path, CompressionLevel.Optimal);
                        using (var os = e.Open()) os.Write(data, 0, data.Length);
                    }

                    AddText("[Content_Types].xml", BuildContentTypesXml());
                    AddText("_rels/.rels", BuildRootRelsXml());
                    AddText("3D/3dmodel.model", BuildRootModelXml(r));
                    AddText("3D/_rels/3dmodel.model.rels", BuildModelRelsXml());
                    AddText("3D/Objects/model_1.model", BuildBBoxObjectModelXml(r));
                    AddText("Metadata/model_settings.config", BuildModelSettingsXml(modelName, r));
                    AddText("Metadata/_rels/model_settings.config.rels", BuildModelSettingsRelsXml());
                    AddText("Metadata/slice_info.config", BuildSliceInfoXml(modelName, mat, st));
                    AddText("Metadata/plate_1.json", BuildPlateJson(modelName, jsonBedType, r, s));
                    AddText("Metadata/project_settings.config", BuildProjectSettingsJson(prof, currBedType, mat, s));
                    AddBytes("Metadata/plate_1.png", pngBig);
                    AddBytes("Metadata/plate_1_small.png", pngSmall);
                    AddBytes("Metadata/top_1.png", pngBig);
                    AddBytes("Metadata/pick_1.png", pngSmall);
                    AddBytes("Metadata/plate_1.gcode", gcodeBytes);
                    AddBytes("Metadata/plate_1.gcode.md5", md5Bytes);
                }
                return ms.ToArray();
            }
        }
    }
}
