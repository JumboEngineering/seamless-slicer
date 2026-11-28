// Seamless Slicer - Oberfläche
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace SeamlessSlicer
{
    class DBPanel : Panel
    {
        public DBPanel()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw
                     | ControlStyles.Selectable, true); // Selectable: bekommt Fokus -> Mausrad
        }
    }

    class NumDef
    {
        public string Key, Label, Unit, Tip; public decimal Min, Max, Inc; public int Dec;
        public Func<Settings, double> Get; public Action<Settings, double> Set;
        public NumBox Ctl;
        public bool Bool; public CheckBox Chk; // Schalter statt Zahlenfeld
    }

    /// <summary>Zahlenfeld ohne Pfeilknöpfe (einfaches Textfeld, keine Reste der Knöpfe bei Bildschirmskalierung):
    /// Wert eintippen und mit Enter oder beim Verlassen übernehmen; Pfeiltasten ↑/↓ und Mausrad ändern um die Schrittweite</summary>
    class NumBox : TextBox
    {
        public decimal Minimum, Maximum = 100, Increment = 1; public int DecimalPlaces;
        decimal val; bool setting, dirty;
        public event EventHandler ValueChanged;

        public NumBox() { BorderStyle = BorderStyle.None; TextAlign = HorizontalAlignment.Left; ShowValue(); }

        public decimal Value
        {
            get { decimal v; return dirty && TryRead(out v) ? Clamp(v) : val; }   // noch nicht übernommene Eingabe zählt schon
            set
            {
                decimal v = Clamp(Math.Round(value, DecimalPlaces));
                bool changed = v != val;
                val = v; dirty = false; ShowValue();
                if (changed && ValueChanged != null) ValueChanged(this, EventArgs.Empty);
            }
        }

        decimal Clamp(decimal v) { return v < Minimum ? Minimum : (v > Maximum ? Maximum : v); }
        void ShowValue() { setting = true; Text = val.ToString("F" + DecimalPlaces, CultureInfo.CurrentCulture); setting = false; }

        bool TryRead(out decimal v)
        {
            string t = Text.Trim();
            return decimal.TryParse(t, NumberStyles.Number & ~NumberStyles.AllowThousands, CultureInfo.CurrentCulture, out v)
                || decimal.TryParse(t.Replace(',', '.'), NumberStyles.Number & ~NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out v);
        }

        void Commit()
        {
            if (!dirty) return;
            decimal v;
            if (TryRead(out v)) Value = v; else { dirty = false; ShowValue(); }
        }

        void Step(int dir) { Commit(); Value = val + dir * Increment; SelectAll(); }

        protected override void OnTextChanged(EventArgs e) { if (!setting) dirty = true; base.OnTextChanged(e); }
        protected override void OnLeave(EventArgs e) { Commit(); base.OnLeave(e); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter) { Commit(); SelectAll(); e.Handled = e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Escape) { dirty = false; ShowValue(); SelectAll(); e.Handled = e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Up || e.KeyCode == Keys.Down) { Step(e.KeyCode == Keys.Up ? 1 : -1); e.Handled = true; }
            base.OnKeyDown(e);
        }
        protected override void OnKeyPress(KeyPressEventArgs e)
        {
            // nur Ziffern, Komma/Punkt, Minus und Steuerzeichen
            char c = e.KeyChar;
            if (!(char.IsDigit(c) || c == ',' || c == '.' || c == '-' || char.IsControl(c))) e.Handled = true;
            base.OnKeyPress(e);
        }
        protected override void WndProc(ref Message m)
        {
            // Mausrad im aktiven Feld: Wert ändern, nicht an die Liste weitergeben (die würde sonst mitscrollen)
            if (m.Msg == 0x020A && Focused)
            {
                int delta = (short)(((long)m.WParam >> 16) & 0xFFFF);
                if (delta != 0) Step(Math.Sign(delta));
                return;
            }
            base.WndProc(ref m);
        }
    }

    /// <summary>Eingabefeld wie bei Orca: schmaler Rahmen, Wert links, Einheit grau rechts im Feld,
    /// Rahmen beim Überfahren und beim Bearbeiten in der Akzentfarbe</summary>
    class InputBox : Panel
    {
        public readonly NumBox Num; public readonly Label UnitLbl;
        public Color Border = Color.FromArgb(205, 205, 210), Accent = Color.FromArgb(0, 150, 136);
        bool hot, focus;

        public InputBox(NumBox nu, string unit)
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Num = nu; Size = new Size(120, 26); Cursor = Cursors.IBeam;
            UnitLbl = new Label { AutoSize = false, Text = unit ?? "", TextAlign = ContentAlignment.MiddleRight, UseMnemonic = false, Cursor = Cursors.IBeam };
            Controls.Add(nu); Controls.Add(UnitLbl); UnitLbl.BringToFront();
            UnitLbl.TextChanged += (s, e) => PerformLayout();
            EventHandler toEdit = (s, e) => { nu.Focus(); nu.Select(0, nu.Text.Length); };
            Click += toEdit; UnitLbl.Click += toEdit;
            nu.Enter += (s, e) => { focus = true; Invalidate(); };
            nu.Leave += (s, e) => { focus = false; Invalidate(); };
            EventHandler on = (s, e) => { hot = true; Invalidate(); }, off = (s, e) => { hot = ClientRectangle.Contains(PointToClient(MousePosition)); Invalidate(); };
            MouseEnter += on; MouseLeave += off; UnitLbl.MouseEnter += on; UnitLbl.MouseLeave += off;
            nu.MouseEnter += on; nu.MouseLeave += off;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            if (Num == null || UnitLbl == null) return;   // noch im Konstruktor
            int pad = (int)Math.Round(6 * DeviceDpi / 96.0);
            int uw = UnitLbl.Text.Length > 0 ? TextRenderer.MeasureText(UnitLbl.Text, UnitLbl.Font).Width + pad : 0;   // Label hat eigenen Innenrand
            int ux = Width - uw - (uw > 0 ? pad / 2 : 0);
            Num.SetBounds(pad, Math.Max(1, (Height - Num.Height) / 2), Math.Max(10, ux - pad - 2), Num.Height);
            UnitLbl.SetBounds(ux, 2, uw, Height - 4);
        }

        protected override void OnBackColorChanged(EventArgs e)
        {
            base.OnBackColorChanged(e);
            if (Num != null) Num.BackColor = BackColor;
            if (UnitLbl != null) UnitLbl.BackColor = BackColor;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent != null ? Parent.BackColor : BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = Shapes.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 3 * DeviceDpi / 96f))
            using (var b = new SolidBrush(BackColor))
            using (var pen = new Pen(hot || focus ? Accent : Border))
            { g.FillPath(b, p); g.DrawPath(pen, p); }
        }
    }

    /// <summary>Häkchen wie bei Orca: kleines Kästchen, angehakt in der Akzentfarbe mit weißem Haken</summary>
    class FlatCheck : CheckBox
    {
        public Color Border = Color.FromArgb(190, 190, 196), Accent = Color.FromArgb(0, 150, 136), Box = Color.White;
        bool hot;
        public FlatCheck()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            AutoSize = false; Size = new Size(20, 20); Cursor = Cursors.Hand; Text = "";
        }
        protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float k = DeviceDpi / 96f, sz = 16 * k, x = (Width - sz) / 2, y = (Height - sz) / 2;
            using (var p = Shapes.Round(new RectangleF(x + 0.5f, y + 0.5f, sz - 1, sz - 1), 3 * k))
            {
                if (Checked)
                {
                    using (var b = new SolidBrush(Accent)) g.FillPath(b, p);
                    using (var pen = new Pen(Color.White, 2 * k) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                        g.DrawLines(pen, new[] { new PointF(x + sz * 0.24f, y + sz * 0.52f), new PointF(x + sz * 0.43f, y + sz * 0.71f), new PointF(x + sz * 0.77f, y + sz * 0.31f) });
                }
                else
                {
                    using (var b = new SolidBrush(Box)) g.FillPath(b, p);
                    using (var pen = new Pen(hot || Focused ? Accent : Border)) g.DrawPath(pen, p);
                }
            }
        }
    }

    /// <summary>Kategorie-Überschrift wie bei Orca: fetter Text, danach eine feine Linie; Klick klappt ein/aus
    /// (kleiner Pfeil am Ende der Linie zeigt den Zustand)</summary>
    class SectionHeader : Control
    {
        public bool Open = true;
        public Color LineColor = Color.FromArgb(225, 225, 230), ArrowColor = Color.Gray;
        public SectionHeader()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Cursor = Cursors.Hand;
        }
        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            var f = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            var ts = TextRenderer.MeasureText(g, Text, Font, Size.Empty, f);
            int ty = (Height - ts.Height) / 2;
            TextRenderer.DrawText(g, Text, Font, new Point(0, ty), ForeColor, f);
            float k = DeviceDpi / 96f, ly = ty + ts.Height * 0.55f, ax = Width - 8 * k;
            using (var pen = new Pen(LineColor)) g.DrawLine(pen, ts.Width + 10 * k, ly, ax - 10 * k, ly);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(ArrowColor, 1.4f * k))
            {
                float a = 3.5f * k;
                if (Open) g.DrawLines(pen, new[] { new PointF(ax - a, ly - a / 2), new PointF(ax, ly + a / 2), new PointF(ax + a, ly - a / 2) });
                else g.DrawLines(pen, new[] { new PointF(ax - a / 2, ly - a), new PointF(ax + a / 2, ly), new PointF(ax - a / 2, ly + a) });
            }
        }
    }

    static class Shapes
    {
        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath(); float d = 2 * rad;
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90); p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure(); return p;
        }
    }

    class Bundle { public SliceResult R; public string G; public GStats St; }

    /// <summary>Farben der Oberfläche: hell (wie bisher) oder dunkel</summary>
    class Theme
    {
        public bool IsDark;
        public Color Back, Page, Text, SubText, Header, Input, InputText, Button, ButtonHover, ButtonBorder, TabOff;
        public Color View, Plate, GridFine, GridCoarse, GridBorder, Outline, ViewText, Dot, Warn;

        public static readonly Theme Light = new Theme
        {
            Back = SystemColors.Control, Page = SystemColors.Window, Text = SystemColors.ControlText, SubText = Color.DimGray,
            Header = Color.FromArgb(228, 233, 241), Input = SystemColors.Window, InputText = SystemColors.WindowText,
            Button = SystemColors.Control, ButtonHover = Color.FromArgb(229, 241, 251), ButtonBorder = Color.FromArgb(173, 173, 173), TabOff = SystemColors.Control,
            View = Color.White, Plate = Color.FromArgb(250, 250, 251), GridFine = Color.FromArgb(232, 232, 236), GridCoarse = Color.FromArgb(200, 200, 208),
            GridBorder = Color.FromArgb(160, 160, 170), Outline = Color.FromArgb(170, 170, 180), ViewText = Color.FromArgb(110, 110, 120),
            Dot = Color.Black, Warn = Color.FromArgb(190, 90, 0)
        };

        public static readonly Theme Dark = new Theme
        {
            IsDark = true,
            Back = Color.FromArgb(32, 33, 36), Page = Color.FromArgb(40, 42, 46), Text = Color.FromArgb(228, 228, 232), SubText = Color.FromArgb(150, 153, 160),
            Header = Color.FromArgb(55, 60, 70), Input = Color.FromArgb(50, 52, 57), InputText = Color.FromArgb(232, 232, 236),
            Button = Color.FromArgb(58, 61, 67), ButtonHover = Color.FromArgb(72, 76, 84), ButtonBorder = Color.FromArgb(88, 92, 100), TabOff = Color.FromArgb(32, 33, 36),
            View = Color.FromArgb(30, 31, 34), Plate = Color.FromArgb(44, 46, 50), GridFine = Color.FromArgb(52, 54, 59), GridCoarse = Color.FromArgb(70, 73, 80),
            GridBorder = Color.FromArgb(112, 115, 124), Outline = Color.FromArgb(95, 98, 106), ViewText = Color.FromArgb(150, 153, 160),
            Dot = Color.White, Warn = Color.FromArgb(240, 155, 70)
        };
    }

    public class MainForm : Form
    {
        Mesh mesh; string meshPath;
        string lastSaveDir;   // Ordner der letzten G-Code-Speicherung (nur nutzen, wenn noch erreichbar)

        /// <summary>Ordner nur zurückgeben, wenn sein Laufwerk bereit ist – ein ausgeworfener USB-Stick als
        /// Startordner lässt den Windows-Dateidialog sonst hängen.</summary>
        static string ReadyDir(string dir)
        {
            try
            {
                if (string.IsNullOrEmpty(dir)) return null;
                var root = Path.GetPathRoot(dir);
                if (string.IsNullOrEmpty(root) || !new DriveInfo(root).IsReady) return null;
                return Directory.Exists(dir) ? dir : null;
            }
            catch { return null; }
        }
        SliceResult result; string gcode; GStats stats;
        Settings settings = new Settings();
        List<NumDef> defs = new List<NumDef>();
        HashSet<string> collapsed = new HashSet<string> { "Drucker" };
        TextBox startG, endG;
        Label status, layerLbl, info, weightLbl, timeLbl, partsLbl;
        TrackBar layerBar;
        DBPanel layerView; GcodeView view3d;
        Button btnOpen, btnSave;
        Label warnLbl; ToolTip tips = new ToolTip();
        Timer sliceTimer = new Timer { Interval = 600 };
        bool pendingSlice; Mesh lastSlicedMesh;
        bool busy;

        // Sprache und Dunkelmodus (oben rechts)
        bool dark;
        CheckBox chkDark; readonly List<Button> langButtons = new List<Button>();
        readonly List<KeyValuePair<Control, string>> trTexts = new List<KeyValuePair<Control, string>>();   // Steuerelement + deutscher Text
        class CatHeader { public SectionHeader Hdr; public string Cat; public Control Body; }
        const int LabelColW = 200, InputColW = 120;   // Spalten der Einstellungen: Beschriftung | Eingabefeld
        readonly List<KeyValuePair<Control, string>> tipTexts = new List<KeyValuePair<Control, string>>();   // Tooltips (deutsch, für Sprachwechsel)

        /// <summary>Erklärung (z. B. "0 = aus") als Tooltip an Beschriftung und Eingabefeld</summary>
        void Tip(string de, params Control[] cs)
        {
            if (string.IsNullOrEmpty(de)) return;
            foreach (var c in cs)
            {
                tipTexts.Add(new KeyValuePair<Control, string>(c, de));
                foreach (Control sub in c.Controls) tipTexts.Add(new KeyValuePair<Control, string>(sub, de));   // auch das Textfeld im Zahlenfeld
            }
            foreach (var kv in tipTexts) tips.SetToolTip(kv.Key, L10n.T(kv.Value));
        }
        readonly List<CatHeader> headers = new List<CatHeader>();
        readonly List<Button> tabButtons = new List<Button>(); readonly List<Control> tabPages = new List<Control>(); int curTab;
        Font tabFontOn, tabFontOff;
        FlowLayoutPanel settingsFlow; Label hintLbl; readonly List<Label> noteLabels = new List<Label>();
        string statusFmt = "STL- oder STEP-Datei hierher ziehen oder „Modell öffnen…“ klicken."; object[] statusArgs = new object[0];
        Theme Th { get { return dark ? Theme.Dark : Theme.Light; } }

        [System.Runtime.InteropServices.DllImport("uxtheme.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern int SetWindowTheme(IntPtr hwnd, string app, string idList);
        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);

        static readonly Color Bg = Color.White;
        static readonly Color CWall = Color.FromArgb(215, 35, 35);    // Wände rot
        static readonly Color CRib = Color.FromArgb(222, 168, 0);     // Rippen gelb (etwas dunkler, auf Weiß gut sichtbar)
        static readonly Color CFill = Color.FromArgb(60, 160, 90);
        static readonly Color CBrim = Color.FromArgb(60, 120, 215);   // Brim blau
        static readonly Color CConn = Color.FromArgb(255, 200, 90);

        string SettingsPath { get { return Path.Combine(Application.StartupPath, "SeamlessSlicer.ini"); } }

        public MainForm()
        {
            Text = "Seamless Slicer";
            Size = new Size(1400, 900);
            MinimumSize = new Size(1000, 650);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9f);
            AllowDrop = true;
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            DragEnter += (s, e) => { if (e.Data.GetDataPresent(DataFormats.FileDrop)) e.Effect = DragDropEffects.Copy; };
            DragDrop += (s, e) =>
            {
                var files = (string[])e.Data.GetData(DataFormats.FileDrop);
                if (files != null && files.Length > 0) LoadStl(files[0]);
            };
            DefineSettings();
            LoadSettings();
            BuildUi();
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormClosing += (s, e) => { ReadUi(); SaveSettings(); };
        }

        /// <summary>Pfeiltasten blättern durch die Schichten: ↑/→ = nächste, ↓/← = vorherige (mit Umschalt je 10).
        /// Steht der Cursor in einem Eingabefeld, behalten die Pfeiltasten dort ihre normale Wirkung.</summary>
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            Keys key = keyData & Keys.KeyCode, mod = keyData & Keys.Modifiers;
            bool arrow = key == Keys.Up || key == Keys.Down || key == Keys.Left || key == Keys.Right;
            if (arrow && (mod == Keys.None || mod == Keys.Shift) && layerBar != null && layerBar.Maximum > 0 && !InputFocused())
            {
                int d = (key == Keys.Up || key == Keys.Right) ? 1 : -1;
                if (mod == Keys.Shift) d *= 10;
                layerBar.Value = Math.Max(layerBar.Minimum, Math.Min(layerBar.Maximum, layerBar.Value + d));
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        bool InputFocused()
        {
            Control c = ActiveControl;
            while (c is ContainerControl && ((ContainerControl)c).ActiveControl != null) c = ((ContainerControl)c).ActiveControl;
            for (var p = c; p != null; p = p.Parent)
                if (p is TextBoxBase || p is ComboBox) return true;
            return false;
        }

        /// <summary>Zahlenfeld: Beschriftung, Einheit (grau im Feld) und Erklärung (Tooltip, z. B. "0 = aus")</summary>
        void Def(string key, string label, string unit, string tip, decimal min, decimal max, int dec, decimal inc, Func<Settings, double> get, Action<Settings, double> set)
        {
            defs.Add(new NumDef { Key = key, Label = label, Unit = unit, Tip = tip, Min = min, Max = max, Dec = dec, Inc = inc, Get = get, Set = set });
        }
        void Cat(string name) { defs.Add(new NumDef { Key = "#", Label = name }); }
        void Note(string text) { defs.Add(new NumDef { Key = "!", Label = text }); }
        void Bool(string key, string label, string tip, Func<Settings, double> get, Action<Settings, double> set)
        {
            defs.Add(new NumDef { Key = key, Label = label, Tip = tip, Bool = true, Get = get, Set = set });
        }

        void DefineSettings()
        {
            Cat("Modell");
            Def("Scale", "Skalierung", "%", null, 1, 1000, 0, 5, s => s.Scale, (s, v) => s.Scale = v);
            Def("ArcRes", "Kurvenauflösung", "°", "Winkel je Schritt beim Nachbilden runder Bögen (0 = aus, Facetten wie in der Datei)", 0, 15, 1, 0.5m, s => s.ArcRes, (s, v) => s.ArcRes = v);
            Bool("IslandBridge", "Mehrere Teile mit Opferbrücke verbinden", null, s => s.IslandBridge, (s, v) => s.IslandBridge = v);
            Cat("Kreuzrippen");
            Def("RibDepth", "Rippentiefe nach innen", "mm", "0 = keine Rippen", 0, 50, 1, 0.5m, s => s.RibDepth, (s, v) => s.RibDepth = v);
            Def("RibSpacing", "Rippenabstand", "mm", "normal entlang der Wand, im Schalenmodus entlang der Mittellinie", 3, 200, 1, 1, s => s.RibSpacing, (s, v) => s.RibSpacing = v);
            Def("RibAngle", "Rippenwinkel", "°", "Winkel zur Senkrechten", 0, 75, 0, 5, s => s.RibAngle, (s, v) => s.RibAngle = v);
            Def("MaxOverhang", "Max. Überhang beim Rippenwachstum", "°", null, 10, 80, 0, 5, s => s.MaxOverhang, (s, v) => s.MaxOverhang = v);
            Bool("CornerCross", "Rippen in Ecken über die Winkelhalbierende", null, s => s.CornerCross, (s, v) => s.CornerCross = v);
            Bool("AdaptRibCount", "Rippenzahl an Umfang anpassen (2 → 1)", null, s => s.AdaptRibCount, (s, v) => s.AdaptRibCount = v);
            Bool("KissStagger", "Rippen in der Mitte überlappen", null, s => s.KissStagger, (s, v) => s.KissStagger = v);
            Def("KissShift", "Treffpunkt innen/außen versetzen", "%", "in % des Abstands zwischen den Wänden", 0, 80, 0, 5, s => s.KissShift, (s, v) => s.KissShift = v);
            Bool("InnerRibs", "Eigene Rippen an der Innenwand", null, s => s.InnerRibs, (s, v) => s.InnerRibs = v);
            Def("NearGap", "Spalt innen/außen verschweißen bis", "mm", "0 = aus", 0, 10, 1, 0.5m, s => s.NearGap, (s, v) => s.NearGap = v);
            // Schalenmodus: eigene Kategorie
            Cat("Schalenmodus");
            Bool("Shell", "Schalenmodus einschalten", null, s => s.Shell, (s, v) => s.Shell = v);
            Bool("ShellHoleCut", "Löcher nur aussparen (keine Lochwand)", "Querrippen laufen von vorne bis hinten durch und enden am Loch; das Loch bekommt keine eigene Wand", s => s.ShellHoleCut, (s, v) => s.ShellHoleCut = v);
            Def("ShellGrowAngle","Wachstumswinkel der Rippen", "°", "Winkel zur Senkrechten", 10, 80, 0, 5, s => s.ShellGrow, (s, v) => s.ShellGrowAngle = v);
            Def("ShellLight", "Rippen leichter", "%", "Zwischen den Kreuzungen kürzen (0 = aus, 100 = bis zur Mindesttiefe)", 0, 100, 0, 5, s => s.ShellLight, (s, v) => s.ShellLight = v);
            Def("ShellMinDepth", "Mindesttiefe der Rippen", "mm", "ab Wand (0 = Rippe verschwindet ganz)", 0, 20, 1, 0.1m, s => s.ShellMinDepth, (s, v) => s.ShellMinDepth = v);
            Def("ShellMidLink", "Verbindungen zwischen zwei Kreuzungen", null, "Anzahl (0 = keine)", 0, 10, 0, 1, s => s.ShellMidLink, (s, v) => s.ShellMidLink = v);
            Note("Querrippen rechtwinklig zur Mittellinie der Form (für Flügel, Leitwerke, Ruder). Rippenabstand (hier entlang der Mittellinie), Rippenwinkel und „Rippen in der Mitte überlappen“ aus „Kreuzrippen“ gelten auch hier.\n" +
                 "Leichtere Rippen: Die beiden Hälften verbinden sich nur noch an den Kreuzungen (dort weiter überlappend). Danach werden sie kürzer – 100 % bis hinunter zur Mindesttiefe, 50 % halb so weit – und wachsen bis zur nächsten Kreuzung im Wachstumswinkel nach.");
            Cat("Schichten");
            Def("LayerH", "Schichthöhe", "mm", null, 0.05m, 0.8m, 2, 0.02m, s => s.LayerH, (s, v) => s.LayerH = v);
            Def("FirstH", "Erste Schicht", "mm", null, 0.05m, 0.8m, 2, 0.01m, s => s.FirstH, (s, v) => s.FirstH = v);
            Def("WallW", "Wandstärke", "mm", null, 0.15m, 2.0m, 2, 0.05m, s => s.LineW, (s, v) => s.LineW = v);
            Def("RibW", "Rippe je Zug", "mm", "Breite eines Zuges – eine Rippe besteht aus 2 Zügen", 0.15m, 2.0m, 2, 0.05m, s => s.RibW, (s, v) => s.RibW = v);
            Def("Flow", "Fluss", "%", null, 50, 150, 0, 1, s => s.Flow, (s, v) => s.Flow = v);
            Def("TopLayers", "Deckelschichten", "Schichten", "0 = oben offen", 0, 20, 0, 1, s => s.TopLayers, (s, v) => s.TopLayers = v);
            Def("BottomLayers", "Bodenschichten", "Schichten", "0 = unten offen", 0, 20, 0, 1, s => s.BottomLayers, (s, v) => s.BottomLayers = v);
            Def("Brim", "Brim", "Linien", null, 0, 40, 0, 1, s => s.Brim, (s, v) => s.Brim = v);
            Cat("Geschwindigkeit & Temperatur");
            Def("Speed2", "Außenwand", "mm/s", null, 5, 300, 0, 5, s => s.Speed, (s, v) => s.Speed = v);
            Def("RibSpeed", "Rippen", "mm/s", null, 5, 300, 0, 5, s => s.RibSpeed, (s, v) => s.RibSpeed = v);
            Def("InfillSpeed", "Boden-Füllung", "mm/s", null, 5, 300, 0, 5, s => s.InfillSpeed, (s, v) => s.InfillSpeed = v);
            Def("FirstSpeed2", "Erste Schicht", "mm/s", null, 5, 100, 0, 1, s => s.FirstSpeed, (s, v) => s.FirstSpeed = v);
            Def("TravelSpeed", "Leerfahrten", "mm/s", null, 20, 500, 0, 10, s => s.TravelSpeed, (s, v) => s.TravelSpeed = v);
            Def("Accel", "Beschleunigung", "mm/s²", "0 = Einstellung des Druckers", 0, 20000, 0, 100, s => s.Accel, (s, v) => s.Accel = v);
            Def("MaxFlow", "Max. Volumenstrom", "mm³/s", "0 = aus", 0, 50, 1, 0.5m, s => s.MaxFlow, (s, v) => s.MaxFlow = v);
            Def("MinLayerTime", "Min. Schichtzeit", "s", null, 0, 60, 0, 1, s => s.MinLayerTime, (s, v) => s.MinLayerTime = v);
            Def("Retract", "Rückzug", "mm", null, 0, 10, 1, 0.1m, s => s.Retract, (s, v) => s.Retract = v);
            Def("NozzleT", "Düse", "°C", null, 150, 300, 0, 5, s => s.NozzleT, (s, v) => s.NozzleT = v);
            Def("BedT", "Bett", "°C", null, 0, 120, 0, 5, s => s.BedT, (s, v) => s.BedT = v);
            Def("Fan", "Lüfter ab Schicht 3", "%", null, 0, 100, 0, 5, s => s.Fan, (s, v) => s.Fan = v);
            Cat("Drucker");
            Def("NozzleDia", "Düsen-Ø", "mm", "Wird in den G-Code-Kopf geschrieben (z. B. für Drucker-Display / Düsenprüfung)", 0.1m, 2.0m, 2, 0.05m, s => s.NozzleDia, (s, v) => s.NozzleDia = v);
            Def("FilDia", "Filament-Ø", "mm", null, 1, 3, 2, 0.01m, s => s.FilDia, (s, v) => s.FilDia = v);
            Def("Density", "Materialdichte", "g/cm³", "PLA 1,24", 0.5m, 3m, 2, 0.01m, s => s.Density, (s, v) => s.Density = v);
            Def("BedX", "Bett X", "mm", null, 50, 1000, 0, 10, s => s.BedX, (s, v) => s.BedX = v);
            Def("BedY", "Bett Y", "mm", null, 50, 1000, 0, 10, s => s.BedY, (s, v) => s.BedY = v);
            Def("BedZ", "Max. Höhe Z", "mm", null, 50, 1000, 0, 10, s => s.BedZ, (s, v) => s.BedZ = v);
        }

        // ------------------------------------------------------------ UI-Aufbau
        void BuildUi()
        {
            // Mitte: Ansichten
            var center = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 2, Padding = new Padding(6) };
            center.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            center.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            center.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));   // Schicht-Regler senkrecht rechts
            center.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            center.RowStyles.Add(new RowStyle(SizeType.AutoSize));   // Schichtangabe | Legende, Zeit, Gewicht

            layerView = new DBPanel { Dock = DockStyle.Fill, BackColor = Bg, Margin = new Padding(4) };
            layerView.Paint += PaintLayer;
            layerView.MouseDown += (s, e) => layerView.Focus();   // Klick in die Ansicht: Pfeiltasten blättern wieder durch die Schichten
            // 3D-Ansicht mit OpenGL (Bedienung: siehe GcodeView)
            view3d = new GcodeView { Dock = DockStyle.Fill, Background = Bg, Margin = new Padding(4) };
            view3d.KindColor = KindColor;
            view3d.SetBed(settings.BedX, settings.BedY);
            center.Controls.Add(layerView, 0, 0);
            center.Controls.Add(view3d, 1, 0);

            // Schicht-Regler senkrecht rechts neben der 3D-Ansicht (wie Cura/Orca): oben = höchste Schicht
            layerBar = new TrackBar { Orientation = Orientation.Vertical, Dock = DockStyle.Fill, Minimum = 0, Maximum = 0, TickStyle = TickStyle.None,
                                      SmallChange = 1, LargeChange = 10, Margin = new Padding(2, 4, 0, 4), AutoSize = false, Width = 34 };
            layerBar.ValueChanged += (s, e) => { UpdateLayerLabel(); layerView.Invalidate(); view3d.ShowLayer = layerBar.Value; };
            center.Controls.Add(layerBar, 2, 0);
            // darunter: aktuelle Schicht, mit Knöpfen für einzelne Schritte
            var layerRow = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Top, WrapContents = false, Margin = new Padding(0) };
            Func<string, int, Button> stepBtn = (txt, d) =>
            {
                var b = new Button { Text = txt, Width = 34, Height = 28, Margin = new Padding(4, 0, 0, 0), FlatStyle = FlatStyle.System };
                b.Click += (s, e) => { if (layerBar.Maximum > 0) layerBar.Value = Math.Max(layerBar.Minimum, Math.Min(layerBar.Maximum, layerBar.Value + d)); };
                return b;
            };
            layerLbl = new Label { AutoSize = true, Anchor = AnchorStyles.Left, Text = "", Font = new Font(Font.FontFamily, 10f, FontStyle.Bold), Margin = new Padding(8, 5, 3, 0) };
            layerRow.Controls.Add(stepBtn("▼", -1));
            layerRow.Controls.Add(stepBtn("▲", 1));
            layerRow.Controls.Add(layerLbl);
            center.Controls.Add(layerRow, 0, 1);
            var infoRow = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, AutoSize = true };
            infoRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            infoRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            info = new Label { AutoSize = true, Anchor = AnchorStyles.Left, UseMnemonic = false };
            Tr(info, "Rot: Wand · Gelb: Rippen · Grün: Boden/Deckel · Blau: Brim");
            var totals = new TableLayoutPanel { ColumnCount = 1, RowCount = 3, AutoSize = true, Anchor = AnchorStyles.Right, Margin = new Padding(0) };
            timeLbl = new Label { AutoSize = true, Anchor = AnchorStyles.Right, Font = new Font(Font.FontFamily, 11f, FontStyle.Bold) };
            weightLbl = new Label { AutoSize = true, Anchor = AnchorStyles.Right, Font = new Font(Font.FontFamily, 11f, FontStyle.Bold) };
            partsLbl = new Label { AutoSize = true, Anchor = AnchorStyles.Right, UseMnemonic = false, Margin = new Padding(3, 0, 3, 0), TextAlign = ContentAlignment.TopRight };   // Gewicht je Bauteil
            UpdateTotals();
            totals.Controls.Add(timeLbl, 0, 0);
            totals.Controls.Add(weightLbl, 0, 1);
            totals.Controls.Add(partsLbl, 0, 2);
            infoRow.Controls.Add(info, 0, 0);
            infoRow.Controls.Add(totals, 1, 0);
            center.Controls.Add(infoRow, 1, 1);
            center.SetColumnSpan(infoRow, 2);
            Controls.Add(center);

            // Links: Einstellungen – eigene Reiterleiste (die Windows-Reiter lassen sich nicht dunkel färben)
            var left = new Panel { Dock = DockStyle.Left, Width = 376, Padding = new Padding(4, 4, 0, 0) };
            var tabStrip = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false, Margin = new Padding(0), Padding = new Padding(0) };
            var pageSet = new Panel { Dock = DockStyle.Fill };
            var pageG = new Panel { Dock = DockStyle.Fill, Visible = false };
            // Einklappbare Kategorien: Kopfzeile (Knopf) + Tabelle mit den Werten
            var flow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(8, 2, 4, 8) };
            settingsFlow = flow;
            TableLayoutPanel tbl = null;
            int row = 0;
            foreach (var d in defs)
            {
                if (d.Key == "#")
                {
                    // Kategorie wie bei Orca: fette Überschrift mit feiner Linie, darunter eingerückt Beschriftung | Eingabefeld
                    string cat = d.Label;   // deutscher Name bleibt Schlüssel (eingeklappte Kategorien in der ini)
                    var t = new TableLayoutPanel { ColumnCount = 2, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = new Padding(12, 0, 0, 6) };
                    t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, LabelColW));
                    t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, InputColW));
                    t.Visible = !collapsed.Contains(cat);
                    var hdr = new SectionHeader { Width = 12 + LabelColW + InputColW, Height = 30, Font = new Font(Font.FontFamily, 10f, FontStyle.Bold), Margin = new Padding(0, 6, 0, 2) };
                    var ch = new CatHeader { Hdr = hdr, Cat = cat, Body = t };
                    headers.Add(ch);
                    HeaderText(ch);
                    hdr.Click += (s, e) =>
                    {
                        t.Visible = !t.Visible;
                        HeaderText(ch);
                        if (t.Visible) collapsed.Remove(cat); else collapsed.Add(cat);
                    };
                    flow.Controls.Add(hdr); flow.Controls.Add(t);
                    tbl = t; row = 0;
                    continue;
                }
                if (d.Key == "!")
                {
                    // Hinweis in der Kategorie (grau, über beide Spalten)
                    var note = new Label { AutoSize = true, MaximumSize = new Size(LabelColW + InputColW - 6, 0), UseMnemonic = false, Margin = new Padding(0, 4, 3, 6) };
                    Tr(note, d.Label);
                    noteLabels.Add(note);
                    tbl.Controls.Add(note, 0, row); tbl.SetColumnSpan(note, 2); row++;
                    continue;
                }
                var lb = new Label { AutoSize = true, MaximumSize = new Size(LabelColW - 8, 0), Anchor = AnchorStyles.Left, UseMnemonic = false, Margin = new Padding(0, 3, 8, 3) };
                Tr(lb, d.Label);
                if (d.Bool)
                {
                    // Schalter: Beschriftung links, Kästchen am Anfang der Eingabespalte
                    var cb = new FlatCheck { Checked = d.Get(settings) > 0.5, Anchor = AnchorStyles.Left, Margin = new Padding(0, 4, 0, 4) };
                    d.Chk = cb;
                    lb.Click += (s, e) => cb.Checked = !cb.Checked;
                    lb.Cursor = Cursors.Hand;
                    Tip(d.Tip, lb, cb);
                    tbl.Controls.Add(lb, 0, row); tbl.Controls.Add(cb, 1, row); row++;
                    continue;
                }
                var nu = new NumBox { Minimum = d.Min, Maximum = d.Max, DecimalPlaces = d.Dec, Increment = d.Inc };
                nu.Value = Clamp((decimal)d.Get(settings), d.Min, d.Max);
                d.Ctl = nu;
                var box = new InputBox(nu, null) { Width = InputColW, Height = 26, Anchor = AnchorStyles.Left, Margin = new Padding(0, 3, 0, 3) };
                if (!string.IsNullOrEmpty(d.Unit)) Tr(box.UnitLbl, d.Unit);
                Tip(d.Tip, lb, box, nu);
                tbl.Controls.Add(lb, 0, row); tbl.Controls.Add(box, 1, row); row++;
            }
            hintLbl = new Label { AutoSize = true, MaximumSize = new Size(12 + LabelColW + InputColW, 0), Margin = new Padding(0, 14, 0, 0), UseMnemonic = false };
            Tr(hintLbl, "Kategorien per Klick auf die Überschrift ein- und ausklappen.\n\n" +
                        "Rippen ragen von der Außenwand nach innen und kreuzen sich diagonal (Rautenmuster). " +
                        "Die Spitze berührt die gegenüberliegende Wand nicht – wo es zu eng ist, wird die Rippe gekürzt oder weggelassen. In Ecken laufen die Rippen über die Winkelhalbierende, bis sie die Rippen der anderen Wand berühren, und verschweißen dort.");
            flow.Controls.Add(hintLbl);
            pageSet.Controls.Add(flow);

            var gl = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(6) };
            gl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            gl.RowStyles.Add(new RowStyle(SizeType.Percent, 60));
            gl.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            gl.RowStyles.Add(new RowStyle(SizeType.Percent, 40));
            var lblStart = new Label { AutoSize = true, UseMnemonic = false };
            Tr(lblStart, "Start-G-Code (Platzhalter {NOZZLE}, {BED}):");
            gl.Controls.Add(lblStart, 0, 0);
            startG = new TextBox { Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false, Dock = DockStyle.Fill, Font = new Font("Consolas", 9f) };
            startG.Text = settings.StartG.Replace("\n", "\r\n");
            gl.Controls.Add(startG, 0, 1);
            var lblEnd = new Label { AutoSize = true, UseMnemonic = false };
            Tr(lblEnd, "End-G-Code:");
            gl.Controls.Add(lblEnd, 0, 2);
            endG = new TextBox { Multiline = true, ScrollBars = ScrollBars.Both, WordWrap = false, Dock = DockStyle.Fill, Font = new Font("Consolas", 9f) };
            endG.Text = settings.EndG.Replace("\n", "\r\n");
            gl.Controls.Add(endG, 0, 3);
            pageG.Controls.Add(gl);

            tabPages.Add(pageSet); tabPages.Add(pageG);
            foreach (var cap in new[] { "Einstellungen", "Start-/End-G-Code" })
            {
                int idx = tabButtons.Count;
                var tb = new Button { AutoSize = true, FlatStyle = FlatStyle.Flat, UseMnemonic = false, Margin = new Padding(0, 0, 2, 0), Padding = new Padding(8, 2, 8, 2), Cursor = Cursors.Hand };
                tb.FlatAppearance.BorderSize = 1;
                Tr(tb, cap);
                tb.Click += (s, e) => SelectTab(idx);
                tabButtons.Add(tb); tabStrip.Controls.Add(tb);
            }
            left.Controls.Add(pageSet); left.Controls.Add(pageG); left.Controls.Add(tabStrip);
            Controls.Add(left);

            // Oben: Knöpfe, Status und Hinweise links – Dunkelmodus und Sprache rechts
            var topBar = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, RowCount = 1, Padding = new Padding(0) };
            topBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            topBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            var top = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, Padding = new Padding(6), WrapContents = false, Margin = new Padding(0) };
            btnOpen = new Button { AutoSize = true, Padding = new Padding(8, 3, 8, 3) };
            Tr(btnOpen, "Modell öffnen…");
            btnOpen.Click += (s, e) =>
            {
                // Startordner fest vorgeben (Ordner des letzten Modells bzw. des Programms), damit Windows nicht den
                // zuletzt benutzten Ordner nimmt – liegt der auf einem ausgeworfenen Stick, hängt der Dialog
                string startDir = ReadyDir(meshPath != null ? Path.GetDirectoryName(meshPath) : null)
                                  ?? ReadyDir(Path.Combine(Application.StartupPath, "Test Modelle")) ?? Application.StartupPath;
                using (var d = new OpenFileDialog { Filter = L10n.T("3D-Modelle (*.stl;*.step;*.stp)|*.stl;*.step;*.stp|STL (*.stl)|*.stl|STEP (*.step;*.stp)|*.step;*.stp|Alle Dateien|*.*"),
                                                    InitialDirectory = startDir, RestoreDirectory = true })
                    if (d.ShowDialog(this) == DialogResult.OK) LoadStl(d.FileName);
            };
            btnSave = new Button { AutoSize = true, Padding = new Padding(8, 3, 8, 3), Enabled = false };
            Tr(btnSave, "G-Code speichern…");
            btnSave.Click += (s, e) => SaveGcode();
            status = new Label { AutoSize = true, Padding = new Padding(10, 8, 0, 0), UseMnemonic = false };
            warnLbl = new Label { AutoSize = true, Padding = new Padding(16, 8, 0, 0), Text = "", MaximumSize = new Size(900, 0), UseMnemonic = false };
            top.Controls.Add(btnOpen); top.Controls.Add(btnSave); top.Controls.Add(status); top.Controls.Add(warnLbl);
            var right = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Padding = new Padding(6, 8, 10, 6), Margin = new Padding(0), Anchor = AnchorStyles.Top | AnchorStyles.Right };
            chkDark = new CheckBox { AutoSize = true, Checked = dark, Margin = new Padding(0, 5, 16, 0), UseMnemonic = false };
            Tr(chkDark, "Dunkelmodus");
            chkDark.CheckedChanged += (s, e) => { dark = chkDark.Checked; ApplyTheme(); SaveSettings(); };
            right.Controls.Add(chkDark);
            // Sprache als Umschalter "Deutsch | English" (lässt sich hell und dunkel einfärben)
            foreach (var name in new[] { "Deutsch", "English" })
            {
                bool en = name == "English";
                var lb = new Button { Text = name, AutoSize = true, FlatStyle = FlatStyle.Flat, UseMnemonic = false, Cursor = Cursors.Hand,
                                      Margin = new Padding(0), Padding = new Padding(6, 1, 6, 1) };
                lb.Click += (s, e) => { if (L10n.En == en) return; L10n.En = en; StyleLang(); ApplyLanguage(); SaveSettings(); };
                langButtons.Add(lb); right.Controls.Add(lb);
            }
            topBar.Controls.Add(top, 0, 0); topBar.Controls.Add(right, 1, 0);
            Controls.Add(topBar);
            topBar.SizeChanged += (s, e) => FitWarnings();
            SetStatus(statusFmt);

            // Automatisch neu slicen bei jeder Änderung einer Einstellung
            sliceTimer.Tick += (s, e) => { sliceTimer.Stop(); DoSlice(); };
            foreach (var d in defs)
            {
                if (d.Ctl != null) d.Ctl.ValueChanged += (s, e) => RequestSlice();
                if (d.Chk != null) d.Chk.CheckedChanged += (s, e) => RequestSlice();
            }
            startG.TextChanged += (s, e) => RequestSlice();
            endG.TextChanged += (s, e) => RequestSlice();
            SelectTab(0);
            ApplyTheme();
            Shown += (s, e) => { ControlThemes(); TitleBarTheme(); };
        }

        // ------------------------------------------------------------ Sprache
        /// <summary>Text eines Steuerelements in der eingestellten Sprache setzen und für Sprachwechsel merken</summary>
        void Tr(Control c, string de)
        {
            trTexts.Add(new KeyValuePair<Control, string>(c, de));
            c.Text = L10n.T(de);
        }

        void HeaderText(CatHeader h) { h.Hdr.Open = h.Body.Visible; h.Hdr.Text = L10n.T(h.Cat); h.Hdr.Invalidate(); }

        /// <summary>Statuszeile als deutsche Vorlage + Werte – wird beim Sprachwechsel neu übersetzt</summary>
        void SetStatus(string deFmt, params object[] args)
        {
            statusFmt = deFmt; statusArgs = args;
            status.Text = args.Length == 0 ? L10n.T(deFmt) : L10n.F(deFmt, args);
            FitWarnings();
        }

        void UpdateTotals()
        {
            if (stats == null) { weightLbl.Text = L10n.T("Gewicht: –"); timeLbl.Text = L10n.T("Druckzeit: –"); partsLbl.Text = ""; return; }
            var tp = TimeSpan.FromSeconds(stats.PrintS); // reine Druckzeit ohne Aufheizen
            weightLbl.Text = L10n.F("Gewicht: {0:0.0} g", stats.Grams);
            timeLbl.Text = L10n.F("Druckzeit: {0} h {1:00} min", (int)tp.TotalHours, tp.Minutes);
            // Aufteilung: Wände, Rippen, Boden + Deckel, Brim (Summe = Gesamtgewicht)
            var pg = stats.PartGrams;
            partsLbl.Text = L10n.F("Wände {0:0.0} g · Rippen {1:0.0} g\nBoden/Deckel {2:0.0} g · Brim {3:0.0} g", pg[0], pg[1], pg[2], pg[3]);
        }

        void UpdateWarnings()
        {
            var w = result != null ? result.Warnings : new List<string>();
            // Hinweise als Zeile (kein Popup, da bei jeder Änderung neu gesliced wird)
            warnLbl.Text = w.Count > 0 ? "⚠ " + string.Join("   ⚠ ", w) : "";
            tips.SetToolTip(warnLbl, string.Join("\n\n", w));
            FitWarnings();
        }

        /// <summary>Hinweise nur so breit umbrechen, wie links neben den Schaltern oben rechts Platz ist</summary>
        void FitWarnings()
        {
            if (warnLbl == null || warnLbl.Parent == null || langButtons.Count == 0) return;
            var right = langButtons[0].Parent;
            int used = btnOpen.Width + btnOpen.Margin.Horizontal + btnSave.Width + btnSave.Margin.Horizontal + status.Width + status.Margin.Horizontal
                       + warnLbl.Parent.Padding.Horizontal + warnLbl.Margin.Horizontal + right.Width + 8;
            int avail = Math.Max(220, warnLbl.Parent.Parent.ClientSize.Width - used);
            if (warnLbl.MaximumSize.Width != avail) warnLbl.MaximumSize = new Size(avail, 0);
        }

        void StyleLang()
        {
            var t = Th;
            for (int i = 0; i < langButtons.Count; i++)
            {
                var b = langButtons[i]; bool on = (i == 1) == L10n.En;
                b.BackColor = on ? (t.IsDark ? Color.FromArgb(70, 110, 170) : Color.FromArgb(0, 120, 215)) : (t.IsDark ? t.Button : SystemColors.Window);
                b.ForeColor = on ? Color.White : t.Text;
                b.FlatAppearance.BorderColor = t.IsDark ? t.ButtonBorder : Color.FromArgb(173, 173, 173);
                b.FlatAppearance.MouseOverBackColor = on ? b.BackColor : t.ButtonHover;
            }
        }

        void ApplyLanguage()
        {
            SuspendLayout();
            foreach (var kv in trTexts) kv.Key.Text = L10n.T(kv.Value);
            foreach (var h in headers) HeaderText(h);
            foreach (var kv in tipTexts) tips.SetToolTip(kv.Key, L10n.T(kv.Value));
            SetStatus(statusFmt, statusArgs);
            UpdateTotals(); UpdateLayerLabel();
            ResumeLayout(true);
            UpdateWarnings();
            layerView.Invalidate(); view3d.UpdateTexts();
        }

        // ------------------------------------------------------------ Dunkelmodus
        void SelectTab(int i)
        {
            curTab = i;
            for (int k = 0; k < tabPages.Count; k++) tabPages[k].Visible = k == i;
            StyleTabs();
        }

        void StyleTabs()
        {
            var t = Th;
            for (int k = 0; k < tabButtons.Count; k++)
            {
                var b = tabButtons[k]; bool on = k == curTab;
                b.BackColor = on ? t.Page : t.TabOff;
                b.ForeColor = t.Text;
                if (tabFontOn == null) { tabFontOn = new Font(Font, FontStyle.Bold); tabFontOff = new Font(Font, FontStyle.Regular); }
                b.Font = on ? tabFontOn : tabFontOff;
                b.FlatAppearance.BorderColor = t.IsDark ? t.ButtonBorder : Color.FromArgb(200, 200, 205);
                b.FlatAppearance.MouseOverBackColor = on ? t.Page : t.ButtonHover;
            }
        }

        void ApplyTheme()
        {
            var t = Th;
            SuspendLayout();
            BackColor = t.Back; ForeColor = t.Text;
            StyleTree(this, t);
            foreach (var p in tabPages) p.BackColor = t.Page;
            foreach (var h in headers)
            {
                h.Hdr.BackColor = t.Page; h.Hdr.ForeColor = t.Text;
                h.Hdr.LineColor = t.IsDark ? Color.FromArgb(70, 73, 80) : Color.FromArgb(222, 222, 228);
                h.Hdr.ArrowColor = t.SubText;
                h.Hdr.Invalidate();
            }
            StyleTabs();
            StyleLang();
            hintLbl.ForeColor = t.SubText;
            foreach (var n in noteLabels) n.ForeColor = t.SubText;
            warnLbl.ForeColor = t.Warn;
            layerView.BackColor = t.View;
            view3d.SetTheme(t.View, t.Plate, t.GridFine, t.GridCoarse, t.GridBorder, t.ViewText);
            ResumeLayout(true);
            ControlThemes();
            TitleBarTheme();
            Invalidate(true);
            layerView.Invalidate();
        }

        /// <summary>Dunkle Bildlaufleisten und Drehknöpfe (Windows-Design "DarkMode_Explorer")</summary>
        void ControlThemes()
        {
            string th = dark ? "DarkMode_Explorer" : "Explorer";
            try
            {
                foreach (Control c in new Control[] { settingsFlow, startG, endG })
                    if (c.IsHandleCreated) SetWindowTheme(c.Handle, th, null);
                foreach (var d in defs)
                    if (d.Ctl != null && d.Ctl.IsHandleCreated)
                    {
                        SetWindowTheme(d.Ctl.Handle, th, null);
                        foreach (Control sub in d.Ctl.Controls) if (sub.IsHandleCreated) SetWindowTheme(sub.Handle, th, null);   // Pfeilknöpfe
                    }
            }
            catch { }
        }

        void StyleTree(Control parent, Theme t)
        {
            foreach (Control c in parent.Controls)
            {
                if (c is GcodeView || c == layerView) continue;
                var b = c as Button;
                if (c is InputBox)
                {
                    var ib = (InputBox)c;
                    ib.BackColor = t.Input; ib.Num.ForeColor = t.InputText; ib.UnitLbl.ForeColor = t.SubText;
                    ib.Border = t.IsDark ? Color.FromArgb(82, 86, 94) : Color.FromArgb(205, 205, 210);
                    ib.Invalidate();
                }
                else if (c is FlatCheck)
                {
                    var fc = (FlatCheck)c;
                    fc.BackColor = t.Page; fc.Box = t.Input;
                    fc.Border = t.IsDark ? Color.FromArgb(100, 104, 112) : Color.FromArgb(190, 190, 196);
                    fc.Invalidate();
                }
                else if (b != null && !tabButtons.Contains(b) && !langButtons.Contains(b))
                {
                    if (t.IsDark)
                    {
                        b.FlatStyle = FlatStyle.Flat; b.UseVisualStyleBackColor = false;
                        b.BackColor = t.Button; b.ForeColor = t.Text;
                        b.FlatAppearance.BorderColor = t.ButtonBorder; b.FlatAppearance.MouseOverBackColor = t.ButtonHover;
                    }
                    else
                    {
                        b.FlatStyle = FlatStyle.Standard; b.BackColor = SystemColors.Control; b.ForeColor = SystemColors.ControlText;
                        b.UseVisualStyleBackColor = true;
                    }
                }
                else if (c is TextBox)
                {
                    c.BackColor = t.Input; c.ForeColor = t.InputText;
                }
                else if (c is ComboBox)
                {
                    var cb = (ComboBox)c;
                    cb.FlatStyle = t.IsDark ? FlatStyle.Flat : FlatStyle.Standard;
                    cb.BackColor = t.Input; cb.ForeColor = t.InputText;
                }
                StyleTree(c, t);
            }
        }

        /// <summary>Titelleiste des Fensters hell/dunkel (Windows 10 ab 20H1 bzw. Windows 11)</summary>
        void TitleBarTheme()
        {
            if (!IsHandleCreated) return;
            try
            {
                int on = dark ? 1 : 0;
                if (DwmSetWindowAttribute(Handle, 20, ref on, 4) != 0) DwmSetWindowAttribute(Handle, 19, ref on, 4);
                SetWindowPos(Handle, IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0004 | 0x0020);   // NOSIZE|NOMOVE|NOZORDER|FRAMECHANGED
            }
            catch { }
        }

        static decimal Clamp(decimal v, decimal a, decimal b) { return v < a ? a : (v > b ? b : v); }

        void ReadUi()
        {
            foreach (var d in defs)
            {
                if (d.Ctl != null) d.Set(settings, (double)d.Ctl.Value);
                else if (d.Chk != null) d.Set(settings, d.Chk.Checked ? 1 : 0);
            }
            if (startG != null) settings.StartG = startG.Text.Replace("\r\n", "\n");
            if (endG != null) settings.EndG = endG.Text.Replace("\r\n", "\n");
        }

        // ------------------------------------------------------------ Einstellungen speichern
        void SaveSettings()
        {
            try
            {
                var sb = new StringBuilder();
                foreach (var d in defs) if (d.Get != null) sb.Append(d.Key).Append('=').Append(d.Get(settings).ToString(CultureInfo.InvariantCulture)).Append("\r\n");
                sb.Append("Dark=").Append(dark ? "1" : "0").Append("\r\n");
                sb.Append("Lang=").Append(L10n.En ? "en" : "de").Append("\r\n");
                sb.Append("StartG=").Append(settings.StartG.Replace("\n", "\\n")).Append("\r\n");
                sb.Append("EndG=").Append(settings.EndG.Replace("\n", "\\n")).Append("\r\n");
                sb.Append("Collapsed=").Append(string.Join("|", collapsed)).Append("\r\n");
                File.WriteAllText(SettingsPath, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }

        void LoadSettings()
        {
            try
            {
                if (!File.Exists(SettingsPath)) return;
                double oldShellSp = 0;   // ältere Fassung: eigener Rippenabstand für den Schalenmodus
                foreach (var line in File.ReadAllLines(SettingsPath, Encoding.UTF8))
                {
                    int i = line.IndexOf('='); if (i <= 0) continue;
                    string k = line.Substring(0, i), v = line.Substring(i + 1);
                    if (k == "StartG")
                    {
                        // alter Standard heizte die Düse erst auf 150 °C vor -> direkt Zieltemperatur
                        settings.StartG = v.Replace("\\n", "\n").Replace("M104 S150\nG28", "M104 S{NOZZLE}\nG28");
                        continue;
                    }
                    if (k == "EndG") { settings.EndG = v.Replace("\\n", "\n"); continue; }
                    if (k == "Dark") { dark = v.Trim() == "1"; continue; }
                    if (k == "Lang") { L10n.En = v.Trim().ToLowerInvariant() == "en"; continue; }
                    if (k == "Collapsed")
                    {
                        collapsed.Clear();
                        foreach (var c in v.Split(new[] { '|' }, StringSplitOptions.RemoveEmptyEntries)) collapsed.Add(c);
                        continue;
                    }
                    double dv;
                    if (!double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out dv)) continue;
                    if (k == "ShellSpacing") { oldShellSp = dv; continue; }
                    foreach (var d in defs) if (d.Key == k && d.Set != null) d.Set(settings, dv);
                }
                // Es gibt nur noch einen Rippenabstand: War der Schalenmodus an, gilt dessen bisheriger Abstand
                if (oldShellSp > 0 && settings.Shell > 0.5) settings.RibSpacing = Math.Max(3, Math.Min(200, oldShellSp));
            }
            catch { }
        }

        // ------------------------------------------------------------ Aktionen
        public async void LoadStl(string path)
        {
            if (busy) return;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            bool isStep = ext == ".step" || ext == ".stp";
            try
            {
                if (isStep)
                {
                    busy = true; btnOpen.Enabled = btnSave.Enabled = false;
                    SetStatus("STEP wird umgewandelt (über Bambu Studio)…");
                    try { mesh = await Task.Run(() => StepConverter.Load(path)); }
                    finally { busy = false; btnOpen.Enabled = true; }
                }
                else mesh = Mesh.Load(path);
                meshPath = path;
                Text = "Seamless Slicer – " + Path.GetFileName(path);
                SetStatus("{0}: {1:N0} Dreiecke, {2:0.#} × {3:0.#} × {4:0.#} mm", Path.GetFileName(path), mesh.TriCount,
                    mesh.MaxX - mesh.MinX, mesh.MaxY - mesh.MinY, mesh.MaxZ - mesh.MinZ);
                warnLbl.Text = "";
                DoSlice();
            }
            catch (Exception ex)
            {
                SetStatus("Laden fehlgeschlagen.");
                MessageBox.Show(this, L10n.F("Datei konnte nicht geladen werden:\n{0}", ex.Message), L10n.T("Fehler"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        /// <summary>Automatisch neu slicen, kurz nach der letzten Änderung (Durchklicken rechnet nicht jeden Zwischenwert)</summary>
        void RequestSlice()
        {
            if (mesh == null) return;
            sliceTimer.Stop(); sliceTimer.Start();
        }

        async void DoSlice()
        {
            if (mesh == null) return;
            if (busy) { pendingSlice = true; return; } // nach dem laufenden Slice mit den neuen Werten wiederholen
            ReadUi(); SaveSettings();
            busy = true; btnSave.Enabled = btnOpen.Enabled = false;
            var s = settings.Clone(); var m = mesh;
            var prog = new Progress<int>(p => SetStatus("Slicen… {0} %", p));
            IProgress<int> ip = prog;
            try
            {
                Bundle b = await Task.Run(() =>
                {
                    var r = Slicer.Run(m, s, p => ip.Report(p));
                    GStats st = null;
                    string g = null;
                    if (r.Layers.Count > 0) g = GcodeWriter.Write(r, s, out st);
                    return new Bundle { R = r, G = g, St = st };
                });
                bool hadResult = result != null && result.Layers.Count > 0 && ReferenceEquals(lastSlicedMesh, m);
                int keepLayer = layerBar.Value;
                result = b.R; gcode = b.G; stats = b.St; lastSlicedMesh = m;
                layerBar.Maximum = Math.Max(0, result.Layers.Count - 1);
                // beim automatischen Neu-Slicen gewählte Schicht beibehalten
                layerBar.Value = hadResult ? Math.Min(layerBar.Maximum, keepLayer)
                                           : Math.Min(layerBar.Maximum, Math.Max(0, (int)(result.Layers.Count * 0.4)));
                view3d.ShowLayer = layerBar.Value;
                view3d.SetResult(result, s, !hadResult);   // Stränge werden im Hintergrund in den Grafikspeicher geladen
                UpdateLayerLabel();
                if (stats != null)
                    SetStatus("{0} – {1} Schichten · {2} Rippen je Richtung", Path.GetFileName(meshPath), result.Layers.Count, result.RibsPerFamily);
                UpdateTotals();
                UpdateWarnings();
            }
            catch (Exception ex)
            {
                SetStatus("Fehler beim Slicen.");
                MessageBox.Show(this, ex.ToString(), L10n.T("Fehler"), MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                busy = false; btnOpen.Enabled = true; btnSave.Enabled = gcode != null;
                layerView.Invalidate(); view3d.Invalidate();
                if (pendingSlice) { pendingSlice = false; RequestSlice(); }
            }
        }

        void SaveGcode()
        {
            if (gcode == null) return;
            string startDir = ReadyDir(lastSaveDir) ?? ReadyDir(Path.GetDirectoryName(meshPath)) ?? Application.StartupPath;
            using (var d = new SaveFileDialog { Filter = "G-Code (*.gcode)|*.gcode", FileName = Path.GetFileNameWithoutExtension(meshPath) + "_seamless.gcode",
                                                InitialDirectory = startDir, RestoreDirectory = true })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                lastSaveDir = Path.GetDirectoryName(d.FileName);
                // direkt auf den Datenträger schreiben (nicht nur in den Windows-Cache)
                var bytes = new UTF8Encoding(false).GetBytes(gcode);
                using (var fs = new FileStream(d.FileName, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 16, FileOptions.WriteThrough))
                {
                    fs.Write(bytes, 0, bytes.Length);
                    fs.Flush(true);
                }
                SetStatus("Gespeichert: {0}", d.FileName);
                // auf USB-Stick / SD-Karte gespeichert? -> sicheres Entfernen anbieten
                string drive = DriveEject.RemovableDriveOf(d.FileName);
                if (drive == null) return;
                var ask = MessageBox.Show(this, L10n.F("Der G-Code ist vollständig auf {0} übertragen.\n\nLaufwerk jetzt sicher entfernen?", drive),
                                          L10n.T("Hardware sicher entfernen"), MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (ask != DialogResult.Yes) return;
                Cursor = Cursors.WaitCursor; string err;
                bool ok;
                try { ok = DriveEject.Eject(drive, out err); } finally { Cursor = Cursors.Default; }
                if (ok)
                {
                    SetStatus("Gespeichert, {0} kann jetzt entfernt werden.", drive);
                    MessageBox.Show(this, L10n.F("Das Laufwerk {0} kann jetzt sicher entfernt werden.", drive), L10n.T("Hardware sicher entfernen"), MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                else
                    MessageBox.Show(this, L10n.F("Das Laufwerk {0} konnte nicht ausgeworfen werden.\n{1}\n\nBitte Explorer-Fenster des Laufwerks schließen und erneut versuchen oder über die Taskleiste entfernen.", drive, err),
                                    L10n.T("Hardware sicher entfernen"), MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // Für Tests: G-Code direkt schreiben und Fenster-Screenshot
        public string LastGcode { get { return gcode; } }

        void UpdateLayerLabel()
        {
            if (result == null || result.Layers.Count == 0) { layerLbl.Text = ""; return; }
            var L = result.Layers[layerBar.Value];
            layerLbl.Text = L10n.F("Schicht {0}/{1} · Z {2:0.00} mm · {3}",
                layerBar.Value + 1, result.Layers.Count, L.Z1, L.Spiral ? L10n.F("{0} Rippen", L.Ribs) : L10n.T(layerBar.Value > result.Layers.Count / 2 ? "Deckel" : "Boden"));
        }

        // ------------------------------------------------------------ Zeichnen
        static Color KindColor(byte k)
        {
            switch (k) { case 1: return CRib; case 4: return CConn; case 2: return CFill; case 3: return CBrim; default: return CWall; }
        }

        void DrawStroke(Graphics g, Stroke st, Func<double, double, PointF> T, float width, int alpha, float ribWidth)
        {
            if (st.Pts.Count < 2) return;
            Func<int, float> segWidth = idx =>
            {
                var a = st.Pts[idx - 1]; var b = st.Pts[idx];
                if (b.Kind == 1 || b.Kind == 4) return ribWidth;
                if (b.Kind == 2 && !b.Fade && (a.Thin > 0 || b.Thin > 0))
                    return Math.Max(1.0f, width * (float)Math.Max(0.25, 1.0 - 0.5 * (a.Thin + b.Thin)));
                return width;
            };
            var run = new List<PointF> { T(st.Pts[0].X, st.Pts[0].Y) };
            byte kind = st.Pts[1].Kind;
            float curW = segWidth(1);
            for (int i = 1; i < st.Pts.Count; i++)
            {
                var p = st.Pts[i];
                if (p.Thin >= 1 && st.Pts[i - 1].Thin >= 1)
                {
                    // Fahrt ohne Material (Auslaufrunde: zurück an den Anfang) nicht zeichnen
                    Flush(g, run, kind, curW, alpha);
                    run.Clear(); run.Add(T(p.X, p.Y));
                    if (i + 1 < st.Pts.Count) { kind = st.Pts[i + 1].Kind; curW = segWidth(i + 1); }
                    continue;
                }
                float sw = segWidth(i);
                if (p.Kind != kind || Math.Abs(sw - curW) > 0.25f)
                {
                    Flush(g, run, kind, curW, alpha);
                    var last = run[run.Count - 1]; run.Clear(); run.Add(last); kind = p.Kind; curW = sw;
                }
                run.Add(T(p.X, p.Y));
            }
            Flush(g, run, kind, curW, alpha);
        }

        static void Flush(Graphics g, List<PointF> run, byte kind, float width, int alpha)
        {
            if (run.Count < 2) return;
            if (kind == 3) alpha = Math.Max(alpha, 235); // Brim immer gut sichtbar
            using (var pen = new Pen(Color.FromArgb(alpha, KindColor(kind)), width) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round })
                g.DrawLines(pen, run.ToArray());
        }

        void Placeholder(Graphics g, Control c, string text)
        {
            using (var b = new SolidBrush(Th.ViewText))
            {
                var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center };
                g.DrawString(text, Font, b, new RectangleF(0, 0, c.Width, c.Height), sf);
            }
        }

        void PaintLayer(object sender, PaintEventArgs e)
        {
            var th = Th;
            var g = e.Graphics; g.Clear(th.View); g.SmoothingMode = SmoothingMode.AntiAlias;
            if (result == null || result.Layers.Count == 0) { Placeholder(g, layerView, L10n.T("STL- oder STEP-Datei hierher ziehen")); return; }
            var L = result.Layers[layerBar.Value];
            double minX = result.MinX, maxX = result.MaxX, minY = result.MinY, maxY = result.MaxY;
            // Brim (erste Schicht) ragt über das Teil hinaus -> mit in den Ausschnitt nehmen
            foreach (var st in result.Layers[0].Strokes)
                foreach (var p in st.Pts) { minX = Math.Min(minX, p.X); maxX = Math.Max(maxX, p.X); minY = Math.Min(minY, p.Y); maxY = Math.Max(maxY, p.Y); }
            double lwPad = settings.LineW / 2;
            minX -= lwPad; maxX += lwPad; minY -= lwPad; maxY += lwPad;
            double pad = 24, W = layerView.Width, H = layerView.Height;
            double sc = Math.Min((W - 2 * pad) / Math.Max(1e-3, maxX - minX), (H - 2 * pad) / Math.Max(1e-3, maxY - minY));
            double cx = (minX + maxX) / 2, cy = (minY + maxY) / 2;
            Func<double, double, PointF> T = (x, y) => new PointF((float)(W / 2 + (x - cx) * sc), (float)(H / 2 - (y - cy) * sc));
            DrawPlate(g, T, sc);
            if (L.Outline != null && L.Outline.Count > 2)
            {
                var pts = new PointF[L.Outline.Count];
                for (int i = 0; i < pts.Length; i++) pts[i] = T(L.Outline[i].X, L.Outline[i].Y);
                using (var pen = new Pen(th.Outline, 1)) g.DrawPolygon(pen, pts);
            }
            var grayLoops = new List<List<V2>>(L.Holes); grayLoops.AddRange(L.IslandOutlines);   // Löcher und weitere Teile
            foreach (var hole in grayLoops)
            {
                if (hole.Count < 3) continue;
                var hp = new PointF[hole.Count];
                for (int i = 0; i < hp.Length; i++) hp[i] = T(hole[i].X, hole[i].Y);
                using (var pen = new Pen(th.Outline, 1)) g.DrawPolygon(pen, hp);
            }
            float lw = (float)Math.Max(1, settings.LineW * sc), rw = (float)Math.Max(1, settings.RibW * sc);
            foreach (var st in L.Strokes) DrawStroke(g, st, T, lw, 220, rw);
            // Schalenmodus: Mittellinie, an der sich die Rippen ausrichten (wird nicht gedruckt) – durchscheinend
            if (L.Guide != null && L.Guide.Count > 1)
            {
                // mehrere Abschnitte (Schalenmodus mit Löchern) sind durch NaN-Punkte getrennt
                using (var pen = new Pen(Color.FromArgb(110, 200, 0, 200), Math.Max(1.5f, rw * 0.6f)) { DashStyle = DashStyle.Dash })
                {
                    var run = new List<PointF>();
                    for (int i = 0; i <= L.Guide.Count; i++)
                    {
                        if (i == L.Guide.Count || double.IsNaN(L.Guide[i].X))
                        {
                            if (run.Count > 1) g.DrawLines(pen, run.ToArray());
                            run.Clear(); continue;
                        }
                        run.Add(T(L.Guide[i].X, L.Guide[i].Y));
                    }
                }
            }
            if (L.Strokes.Count > 0 && L.Strokes[L.Strokes.Count - 1].Pts.Count > 0)
            {
                var p = L.Strokes[L.Strokes.Count - 1].Pts[0];
                var q = T(p.X, p.Y);
                using (var dot = new SolidBrush(th.Dot)) g.FillEllipse(dot, q.X - 4, q.Y - 4, 8, 8);
            }
            using (var b = new SolidBrush(th.ViewText))
                g.DrawString(L10n.T("Schichtansicht (Draufsicht)"), Font, b, 8, 8);
        }

        /// <summary>Druckplatte mit 1-mm- und 10-mm-Raster in Grau (wie bei Cura).
        /// pxPerMm entscheidet, ob das feine Raster dicht genug ist, um es zu zeichnen.</summary>
        void DrawPlate(Graphics g, Func<double, double, PointF> T, double pxPerMm)
        {
            double bx = settings.BedX, by = settings.BedY;
            var oldMode = g.SmoothingMode; g.SmoothingMode = SmoothingMode.None;
            var th = Th;
            using (var fine = new Pen(th.GridFine, 1))
            using (var coarse = new Pen(th.GridCoarse, 1))
            using (var border = new Pen(th.GridBorder, 1.5f))
            using (var fill = new SolidBrush(th.Plate))
            {
                g.FillPolygon(fill, new[] { T(0, 0), T(bx, 0), T(bx, by), T(0, by) });
                if (pxPerMm >= 4)
                    for (int i = 1; i < (int)Math.Ceiling(Math.Max(bx, by)); i++)
                    {
                        if (i % 10 == 0) continue;
                        if (i < bx) g.DrawLine(fine, T(i, 0), T(i, by));
                        if (i < by) g.DrawLine(fine, T(0, i), T(bx, i));
                    }
                for (int i = 10; i < (int)Math.Ceiling(Math.Max(bx, by)); i += 10)
                {
                    if (i < bx) g.DrawLine(coarse, T(i, 0), T(i, by));
                    if (i < by) g.DrawLine(coarse, T(0, i), T(bx, i));
                }
                g.DrawPolygon(border, new[] { T(0, 0), T(bx, 0), T(bx, by), T(0, by) });
            }
            g.SmoothingMode = oldMode;
        }

    }
}
