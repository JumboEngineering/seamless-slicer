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
                    return new MaterialSpec { Type = "PLA", FlushTemp = 260, MaxFlow = 12, FlushFlow = 10, VitrTemp = 55, ChamberTemp = 0, RangeHigh = 270, RangeLow = 210, Density = 1.24 };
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

        static string BuildModelSettingsRelsXml() =>
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
            "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">\n" +
            " <Relationship Target=\"/Metadata/plate_1.gcode\" Id=\"rel-1\" Type=\"http://schemas.bambulab.com/package/2021/gcode\"/>\n" +
            "</Relationships>";

        // Bambu Studio recognizes a .gcode.3mf as a pre-sliced print file (and opens it directly in
        // Preview with "Print plate" enabled) ONLY when 3D/3dmodel.model contains no 3D mesh objects
        // (matching Bambu Studio's own SaveStrategy::SkipModel | SaveStrategy::WithGcode export).
        static string BuildRootModelXml() =>
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
            "<model unit=\"millimeter\" xml:lang=\"en-US\" xmlns=\"http://schemas.microsoft.com/3dmanufacturing/core/2015/02\" xmlns:slic3rpe=\"http://schemas.slic3r.org/3mf/2017/06\" xmlns:p=\"http://schemas.microsoft.com/3dmanufacturing/production/2015/06\" requiredextensions=\"p\">\n" +
            " <metadata name=\"Application\">BambuStudio-01.07.07.89</metadata>\n" +
            " <metadata name=\"BambuStudio:3mfVersion\">1</metadata>\n" +
            " <metadata name=\"Title\">SeamlessSlicer</metadata>\n" +
            " <resources>\n" +
            " </resources>\n" +
            " <build/>\n" +
            "</model>";

        static string BuildModelSettingsXml() =>
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
            "<config>\n" +
            "  <plate>\n" +
            "    <metadata key=\"plater_id\" value=\"1\"/>\n" +
            "    <metadata key=\"plater_name\" value=\"\"/>\n" +
            "    <metadata key=\"locked\" value=\"false\"/>\n" +
            "    <metadata key=\"gcode_file\" value=\"Metadata/plate_1.gcode\"/>\n" +
            "    <metadata key=\"thumbnail_file\" value=\"Metadata/plate_1.png\"/>\n" +
            "    <metadata key=\"top_file\" value=\"Metadata/top_1.png\"/>\n" +
            "    <metadata key=\"pick_file\" value=\"Metadata/pick_1.png\"/>\n" +
            "  </plate>\n" +
            "</config>";

        static string BuildCutInformationXml() =>
            "<?xml version=\"1.0\" encoding=\"utf-8\"?>\n" +
            "<objects/>\n";

        static string BuildSliceInfoXml(BambuPrinterProfile prof, string modelName, MaterialSpec mat, GStats st, Settings s)
        {
            string safe = XmlEsc(modelName);
            int predS = Math.Max(1, (int)Math.Round(st.TimeS));
            string nozStr = F2(s.NozzleDia);
            return
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
                "<config>\n" +
                "  <header>\n" +
                "    <header_item key=\"X-BBL-Client-Type\" value=\"slicer\"/>\n" +
                "    <header_item key=\"X-BBL-Client-Version\" value=\"01.07.07.89\"/>\n" +
                "  </header>\n" +
                "  <plate>\n" +
                "    <metadata key=\"index\" value=\"1\"/>\n" +
                "    <metadata key=\"printer_model_id\" value=\"" + XmlEsc(prof.ModelId) + "\"/>\n" +
                "    <metadata key=\"nozzle_diameters\" value=\"" + nozStr + "\"/>\n" +
                "    <metadata key=\"timelapse_type\" value=\"0\"/>\n" +
                "    <metadata key=\"prediction\" value=\"" + predS.ToString(Inv) + "\"/>\n" +
                "    <metadata key=\"weight\" value=\"" + st.Grams.ToString("0.00", Inv) + "\"/>\n" +
                "    <metadata key=\"outside\" value=\"false\"/>\n" +
                "    <metadata key=\"support_used\" value=\"false\"/>\n" +
                "    <metadata key=\"label_object_enabled\" value=\"true\"/>\n" +
                "    <object identify_id=\"14\" name=\"" + safe + "\" skipped=\"false\" />\n" +
                "    <filament id=\"1\" tray_info_idx=\"GFL99\" type=\"" + mat.Type + "\" color=\"#00AE42\" used_m=\"" + st.FilM.ToString("0.00", Inv) + "\" used_g=\"" + st.Grams.ToString("0.00", Inv) + "\" />\n" +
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
                    WriteSingleArr("filament_flow_ratio", F2(Math.Max(0.1, s.Flow / 100.0)));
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
            int extCnt = Math.Max(1, prof.ExtruderCount);
            string RepeatCsv(string val)
            {
                if (extCnt == 1) return val;
                var parts = new string[extCnt];
                for (int k = 0; k < extCnt; k++) parts[k] = val;
                return string.Join(",", parts);
            }

            string bedT = F2(s.BedT);
            string nozT = F2(s.NozzleT);
            string lw = F2(s.LineW);
            string lh = F2(s.LayerH);
            string flh = F2(s.FirstH);
            string spd = F2(s.Speed);
            string flSpd = F2(s.FirstSpeed);
            string trvSpd = F2(s.TravelSpeed);
            string acc = ((int)Math.Round(s.Accel > 0 ? s.Accel : 10000)).ToString(Inv);
            string dens = F2(s.Density > 0.2 ? s.Density : mat.Density);
            string fdia = F2(s.FilDia);
            string flowRatio = F2(Math.Max(0.1, s.Flow / 100.0));
            string maxVol = F2(s.MaxFlow > 0 ? s.MaxFlow : mat.MaxFlow);
            string retLen = F2(s.Retract);
            string fanMax = ((int)Math.Round(Math.Max(0, Math.Min(100, s.Fan)))).ToString(Inv);
            string rangeHigh = F2(Math.Max(mat.RangeHigh, s.NozzleT));
            string rangeLow = F2(mat.RangeLow);
            string vitrT = F2(mat.VitrTemp);
            string chambT = F2(prof.HasChamberHeater ? mat.ChamberTemp : 0.0);
            string minLt = F2(Math.Max(0, s.MinLayerTime));

            // Bambu Studio's ConfigBase::load_from_gcode_file() throws RuntimeError if fewer than
            // 80 recognized key=value options are parsed inside CONFIG_BLOCK_START..CONFIG_BLOCK_END.
            // Emit ~155 standard Bambu Studio 1.7+/2.x options with exact serialized syntax.
            var sb = new StringBuilder(6144);
            sb.Append("; CONFIG_BLOCK_START\n");
            sb.Append("; accel_to_decel_enable = 0\n");
            sb.Append("; accel_to_decel_factor = 50%\n");
            sb.Append("; activate_air_filtration = 0\n");
            sb.Append("; additional_cooling_fan_speed = 0\n");
            sb.Append("; auxiliary_fan = 0\n");
            if (prof.BedExcludeArea != null && prof.BedExcludeArea.Length > 0)
                sb.Append("; bed_exclude_area = ").Append(string.Join(",", prof.BedExcludeArea)).Append('\n');
            sb.Append("; best_object_pos = 0.5,0.5\n");
            sb.Append("; bottom_shell_layers = ").Append(((int)Math.Round(s.BottomLayers)).ToString(Inv)).Append('\n');
            sb.Append("; bottom_shell_thickness = 0\n");
            sb.Append("; bottom_surface_pattern = zig-zag\n");
            sb.Append("; bridge_angle = 0\n");
            sb.Append("; bridge_flow = 1\n");
            sb.Append("; bridge_no_support = 0\n");
            sb.Append("; bridge_speed = 25\n");
            sb.Append("; brim_object_gap = 0\n");
            sb.Append("; brim_type = auto_brim\n");
            sb.Append("; brim_width = ").Append(F2(Math.Max(0, s.Brim) * s.LineW)).Append('\n');
            sb.Append("; chamber_temperatures = ").Append(chambT).Append('\n');
            sb.Append("; close_fan_the_first_x_layers = 1\n");
            sb.Append("; complete_print_exhaust_fan_speed = 80\n");
            sb.Append("; cool_plate_temp = ").Append(bedT).Append('\n');
            sb.Append("; cool_plate_temp_initial_layer = ").Append(bedT).Append('\n');
            sb.Append("; curr_bed_type = ").Append(currBedType).Append('\n');
            sb.Append("; default_acceleration = ").Append(acc).Append('\n');
            sb.Append("; default_filament_colour = \"\"\n");
            sb.Append("; default_jerk = 0\n");
            sb.Append("; default_print_profile = 0.20mm Standard @BBL X1C\n");
            sb.Append("; deretraction_speed = 0\n");
            sb.Append("; detect_narrow_internal_solid_infill = 1\n");
            sb.Append("; detect_overhang_wall = 1\n");
            sb.Append("; detect_thin_wall = 0\n");
            sb.Append("; different_settings_to_system = ;;\n");
            sb.Append("; draft_shield = disabled\n");
            sb.Append("; during_print_exhaust_fan_speed = 60\n");
            sb.Append("; elefant_foot_compensation = 0\n");
            sb.Append("; enable_arc_fitting = 0\n");
            sb.Append("; enable_overhang_bridge_fan = 1\n");
            sb.Append("; enable_overhang_speed = 1\n");
            sb.Append("; enable_pressure_advance = 0\n");
            sb.Append("; enable_prime_tower = 0\n");
            sb.Append("; enable_support = 0\n");
            sb.Append("; enforce_support_layers = 0\n");
            sb.Append("; eng_plate_temp = ").Append(bedT).Append('\n');
            sb.Append("; eng_plate_temp_initial_layer = ").Append(bedT).Append('\n');
            sb.Append("; ensure_vertical_shell_thickness = 1\n");
            sb.Append("; exclude_object = 1\n");
            sb.Append("; extruder_clearance_height_to_lid = 120\n");
            sb.Append("; extruder_clearance_height_to_rod = 40\n");
            sb.Append("; extruder_clearance_max_radius = 68\n");
            sb.Append("; extruder_clearance_radius = 40\n");
            sb.Append("; extruder_colour = ").Append(RepeatCsv("\"\"")).Append('\n');
            sb.Append("; extruder_offset = ").Append(RepeatCsv("0x0")).Append('\n');
            sb.Append("; extruder_type = DirectDrive\n");
            sb.Append("; fan_cooling_layer_time = 60\n");
            sb.Append("; fan_max_speed = ").Append(fanMax).Append('\n');
            sb.Append("; fan_min_speed = ").Append(fanMax).Append('\n');
            sb.Append("; filament_colour = #00AE42\n");
            sb.Append("; filament_cost = 0\n");
            sb.Append("; filament_density = ").Append(dens).Append('\n');
            sb.Append("; filament_diameter = ").Append(fdia).Append('\n');
            sb.Append("; filament_flow_ratio = ").Append(flowRatio).Append('\n');
            sb.Append("; filament_ids = \"GFL99\"\n");
            sb.Append("; filament_is_support = 0\n");
            sb.Append("; filament_max_volumetric_speed = ").Append(maxVol).Append('\n');
            sb.Append("; filament_minimal_purge_on_wipe_tower = 15\n");
            sb.Append("; filament_settings_id = \"Generic ").Append(mat.Type).Append("\"\n");
            sb.Append("; filament_soluble = 0\n");
            sb.Append("; filament_type = ").Append(mat.Type).Append('\n');
            sb.Append("; filter_out_gap_fill = 0\n");
            sb.Append("; first_layer_print_sequence = 0\n");
            sb.Append("; flush_into_infill = 0\n");
            sb.Append("; flush_into_objects = 0\n");
            sb.Append("; flush_into_support = 1\n");
            sb.Append("; flush_multiplier = 1\n");
            sb.Append("; full_fan_speed_layer = 2\n");
            sb.Append("; fuzzy_skin = none\n");
            sb.Append("; fuzzy_skin_point_distance = 0.8\n");
            sb.Append("; fuzzy_skin_thickness = 0.3\n");
            sb.Append("; gap_infill_speed = 30\n");
            sb.Append("; gcode_add_line_number = 0\n");
            sb.Append("; gcode_flavor = marlin\n");
            sb.Append("; hot_plate_temp = ").Append(bedT).Append('\n');
            sb.Append("; hot_plate_temp_initial_layer = ").Append(bedT).Append('\n');
            sb.Append("; independent_support_layer_height = 1\n");
            sb.Append("; infill_combination = 0\n");
            sb.Append("; infill_direction = 45\n");
            sb.Append("; infill_jerk = 9\n");
            sb.Append("; infill_wall_overlap = 15%\n");
            sb.Append("; initial_layer_acceleration = 500\n");
            sb.Append("; initial_layer_flow_ratio = 1\n");
            sb.Append("; initial_layer_infill_speed = ").Append(flSpd).Append('\n');
            sb.Append("; initial_layer_jerk = 9\n");
            sb.Append("; initial_layer_line_width = ").Append(lw).Append('\n');
            sb.Append("; initial_layer_print_height = ").Append(flh).Append('\n');
            sb.Append("; initial_layer_speed = ").Append(flSpd).Append('\n');
            sb.Append("; inner_wall_acceleration = 0\n");
            sb.Append("; inner_wall_jerk = 9\n");
            sb.Append("; inner_wall_line_width = ").Append(lw).Append('\n');
            sb.Append("; inner_wall_speed = ").Append(spd).Append('\n');
            sb.Append("; interface_shells = 0\n");
            sb.Append("; internal_bridge_support_thickness = 0\n");
            sb.Append("; internal_solid_infill_line_width = ").Append(lw).Append('\n');
            sb.Append("; internal_solid_infill_pattern = zig-zag\n");
            sb.Append("; internal_solid_infill_speed = ").Append(F2(s.InfillSpeed)).Append('\n');
            sb.Append("; ironing_flow = 10%\n");
            sb.Append("; ironing_pattern = zig-zag\n");
            sb.Append("; ironing_spacing = 0.1\n");
            sb.Append("; ironing_speed = 20\n");
            sb.Append("; ironing_type = no ironing\n");
            sb.Append("; layer_height = ").Append(lh).Append('\n');
            sb.Append("; line_width = ").Append(lw).Append('\n');
            sb.Append("; machine_load_filament_time = 29\n");
            sb.Append("; machine_max_acceleration_e = 5000,5000\n");
            sb.Append("; machine_max_acceleration_extruding = 10000,10000\n");
            sb.Append("; machine_max_acceleration_retracting = 5000,5000\n");
            sb.Append("; machine_max_acceleration_travel = 10000,10000\n");
            sb.Append("; machine_max_acceleration_x = 10000,10000\n");
            sb.Append("; machine_max_acceleration_y = 10000,10000\n");
            sb.Append("; machine_max_acceleration_z = 500,500\n");
            sb.Append("; machine_max_jerk_e = 2.5,2.5\n");
            sb.Append("; machine_max_jerk_x = 10,10\n");
            sb.Append("; machine_max_jerk_y = 10,10\n");
            sb.Append("; machine_max_jerk_z = 0.2,0.4\n");
            sb.Append("; machine_max_speed_e = 120,120\n");
            sb.Append("; machine_max_speed_x = 500,200\n");
            sb.Append("; machine_max_speed_y = 500,200\n");
            sb.Append("; machine_max_speed_z = 12,12\n");
            sb.Append("; machine_min_extruding_rate = 0,0\n");
            sb.Append("; machine_min_travel_rate = 0,0\n");
            sb.Append("; machine_unload_filament_time = 28\n");
            sb.Append("; max_bridge_length = 10\n");
            sb.Append("; max_layer_height = 0\n");
            sb.Append("; max_travel_detour_distance = 0\n");
            sb.Append("; min_bead_width = 85%\n");
            sb.Append("; min_feature_size = 25%\n");
            sb.Append("; min_layer_height = 0.07\n");
            sb.Append("; minimum_sparse_infill_area = 15\n");
            sb.Append("; nozzle_diameter = ").Append(RepeatCsv(nozStr)).Append('\n');
            sb.Append("; nozzle_temperature = ").Append(nozT).Append('\n');
            sb.Append("; nozzle_temperature_initial_layer = ").Append(nozT).Append('\n');
            sb.Append("; nozzle_temperature_range_high = ").Append(rangeHigh).Append('\n');
            sb.Append("; nozzle_temperature_range_low = ").Append(rangeLow).Append('\n');
            sb.Append("; nozzle_type = ").Append(prof.NozzleType).Append('\n');
            sb.Append("; nozzle_volume = ").Append(RepeatCsv("0")).Append('\n');
            sb.Append("; only_one_wall_first_layer = 0\n");
            sb.Append("; ooze_prevention = 0\n");
            sb.Append("; outer_wall_acceleration = ").Append(acc).Append('\n');
            sb.Append("; outer_wall_jerk = 9\n");
            sb.Append("; outer_wall_line_width = ").Append(lw).Append('\n');
            sb.Append("; outer_wall_speed = ").Append(spd).Append('\n');
            sb.Append("; overhang_fan_speed = 100\n");
            sb.Append("; overhang_fan_threshold = 95%\n");
            sb.Append("; pressure_advance = 0.02\n");
            sb.Append("; prime_tower_brim_width = 3\n");
            sb.Append("; prime_tower_width = 35\n");
            sb.Append("; prime_volume = 45\n");
            sb.Append("; print_flow_ratio = 1\n");
            sb.Append("; print_sequence = by layer\n");
            sb.Append("; print_settings_id = 0.20mm Standard @BBL X1C\n");
            sb.Append("; printable_area = 0x0,").Append(F2(prof.BedX)).Append("x0,").Append(F2(prof.BedX)).Append('x').Append(F2(prof.BedY)).Append(",0x").Append(F2(prof.BedY)).Append('\n');
            sb.Append("; printable_height = ").Append(F2(prof.BedZ)).Append('\n');
            sb.Append("; printer_model = ").Append(prof.Model).Append('\n');
            sb.Append("; printer_settings_id = ").Append(printerSettingsId).Append('\n');
            sb.Append("; printer_structure = undefine\n");
            sb.Append("; printer_technology = FFF\n");
            sb.Append("; printer_variant = ").Append(nozStr).Append('\n');
            sb.Append("; raft_contact_distance = 0.1\n");
            sb.Append("; raft_expansion = 1.5\n");
            sb.Append("; raft_first_layer_density = 90%\n");
            sb.Append("; raft_first_layer_expansion = 2\n");
            sb.Append("; raft_layers = 0\n");
            sb.Append("; reduce_crossing_wall = 0\n");
            sb.Append("; reduce_fan_stop_start_freq = 0\n");
            sb.Append("; reduce_infill_retraction = 0\n");
            sb.Append("; required_nozzle_HRC = 0\n");
            sb.Append("; resolution = 0.01\n");
            sb.Append("; retract_before_wipe = 100%\n");
            sb.Append("; retract_length_toolchange = 10\n");
            sb.Append("; retract_lift_above = 0\n");
            sb.Append("; retract_lift_below = 0\n");
            sb.Append("; retract_restart_extra = 0\n");
            sb.Append("; retract_restart_extra_toolchange = 0\n");
            sb.Append("; retract_when_changing_layer = 0\n");
            sb.Append("; retraction_length = ").Append(RepeatCsv(retLen)).Append('\n');
            sb.Append("; retraction_minimum_travel = 2\n");
            sb.Append("; retraction_speed = 30\n");
            sb.Append("; scan_first_layer = 0\n");
            sb.Append("; seam_gap = 15%\n");
            sb.Append("; seam_position = aligned\n");
            sb.Append("; silent_mode = 0\n");
            sb.Append("; single_extruder_multi_material = 0\n");
            sb.Append("; skirt_distance = 2\n");
            sb.Append("; skirt_height = 1\n");
            sb.Append("; skirt_loops = 0\n");
            sb.Append("; slice_closing_radius = 0.049\n");
            sb.Append("; slicing_mode = regular\n");
            sb.Append("; slow_down_for_layer_cooling = 1\n");
            sb.Append("; slow_down_layer_time = ").Append(minLt).Append('\n');
            sb.Append("; slow_down_min_speed = 10\n");
            sb.Append("; solid_infill_filament = 1\n");
            sb.Append("; sparse_infill_acceleration = 100%\n");
            sb.Append("; sparse_infill_anchor = 400%\n");
            sb.Append("; sparse_infill_anchor_max = 20\n");
            sb.Append("; sparse_infill_density = 0%\n");
            sb.Append("; sparse_infill_filament = 1\n");
            sb.Append("; sparse_infill_line_width = ").Append(F2(s.RibW)).Append('\n');
            sb.Append("; sparse_infill_pattern = cubic\n");
            sb.Append("; sparse_infill_speed = ").Append(F2(s.RibSpeed)).Append('\n');
            sb.Append("; spiral_mode = 1\n");
            sb.Append("; standby_temperature_delta = -5\n");
            sb.Append("; support_air_filtration = 0\n");
            sb.Append("; support_angle = 0\n");
            sb.Append("; support_base_pattern = rectilinear\n");
            sb.Append("; support_base_pattern_spacing = 2.5\n");
            sb.Append("; support_bottom_interface_spacing = 0.5\n");
            sb.Append("; support_bottom_z_distance = 0.2\n");
            sb.Append("; support_chamber_temp_control = 0\n");
            sb.Append("; support_critical_regions_only = 0\n");
            sb.Append("; support_expansion = 0\n");
            sb.Append("; support_filament = 1\n");
            sb.Append("; support_interface_bottom_layers = 0\n");
            sb.Append("; support_interface_filament = 1\n");
            sb.Append("; support_interface_loop_pattern = 0\n");
            sb.Append("; support_interface_pattern = rectilinear\n");
            sb.Append("; support_interface_spacing = 0.5\n");
            sb.Append("; support_interface_speed = 80\n");
            sb.Append("; support_interface_top_layers = 3\n");
            sb.Append("; support_line_width = ").Append(lw).Append('\n');
            sb.Append("; support_object_xy_distance = 0.35\n");
            sb.Append("; support_on_build_plate_only = 0\n");
            sb.Append("; support_remove_small_overhang = 1\n");
            sb.Append("; support_speed = 80\n");
            sb.Append("; support_style = default\n");
            sb.Append("; support_threshold_angle = 30\n");
            sb.Append("; support_top_z_distance = 0.2\n");
            sb.Append("; support_type = normal(auto)\n");
            sb.Append("; temperature_vitrification = ").Append(vitrT).Append('\n');
            sb.Append("; textured_plate_temp = ").Append(bedT).Append('\n');
            sb.Append("; textured_plate_temp_initial_layer = ").Append(bedT).Append('\n');
            sb.Append("; thick_bridges = 0\n");
            sb.Append("; timelapse_type = 0\n");
            sb.Append("; top_one_wall_type = all top\n");
            sb.Append("; top_shell_layers = 0\n");
            sb.Append("; top_shell_thickness = 0\n");
            sb.Append("; top_solid_infill_flow_ratio = 1\n");
            sb.Append("; top_surface_acceleration = 500\n");
            sb.Append("; top_surface_jerk = 9\n");
            sb.Append("; top_surface_line_width = ").Append(lw).Append('\n');
            sb.Append("; top_surface_pattern = zig-zag\n");
            sb.Append("; top_surface_speed = ").Append(spd).Append('\n');
            sb.Append("; travel_jerk = 9\n");
            sb.Append("; travel_speed = ").Append(trvSpd).Append('\n');
            sb.Append("; travel_speed_z = 0\n");
            sb.Append("; use_relative_e_distances = 1\n");
            sb.Append("; wall_distribution_count = 1\n");
            sb.Append("; wall_filament = 1\n");
            sb.Append("; wall_generator = arachne\n");
            sb.Append("; wall_infill_order = inner wall/outer wall/infill\n");
            sb.Append("; wall_loops = 1\n");
            sb.Append("; wall_transition_angle = 10\n");
            sb.Append("; wall_transition_filter_deviation = 25%\n");
            sb.Append("; wall_transition_length = 100%\n");
            sb.Append("; wipe = 0\n");
            sb.Append("; wipe_distance = 2\n");
            sb.Append("; wipe_speed = 80%\n");
            sb.Append("; xy_contour_compensation = 0\n");
            sb.Append("; xy_hole_compensation = 0\n");
            sb.Append("; z_hop = 0.4\n");
            sb.Append("; z_hop_types = Spiral Lift\n");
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
                    AddText("3D/3dmodel.model", BuildRootModelXml());
                    AddText("Metadata/model_settings.config", BuildModelSettingsXml());
                    AddText("Metadata/_rels/model_settings.config.rels", BuildModelSettingsRelsXml());
                    AddText("Metadata/cut_information.xml", BuildCutInformationXml());
                    AddText("Metadata/slice_info.config", BuildSliceInfoXml(prof, modelName, mat, st, s));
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
