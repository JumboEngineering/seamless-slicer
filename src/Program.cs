using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace SeamlessSlicer
{
    static class Program
    {
        [DllImport("user32.dll")] static extern bool SetProcessDPIAware();

        [STAThread]
        static int Main(string[] args)
        {
            // Kommandozeile: SeamlessSlicer.exe teil.stl --out teil.gcode  (ohne Fenster)
            int oi = Array.IndexOf(args, "--out");
            if (args.Length >= 3 && oi >= 1)
            {
                try
                {
                    var s = new Settings();
                    string ext = Path.GetExtension(args[0]).ToLowerInvariant();
                    var m = (ext == ".step" || ext == ".stp") ? StepConverter.Load(args[0]) : Mesh.Load(args[0]);
                    var r = Slicer.Run(m, s, null);
                    GStats st;
                    string g = GcodeWriter.Write(r, s, out st);
                    File.WriteAllText(args[oi + 1], g, new UTF8Encoding(false));
                    var report = string.Format("Schichten={0} Zeit={1:0}min Filament={2:0.00}m Gramm={3:0.0} RippenJeRichtung={4}\n{5}",
                        r.Layers.Count, st.TimeS / 60, st.FilM, st.Grams, r.RibsPerFamily, string.Join("\n", r.Warnings));
                    File.WriteAllText(args[oi + 1] + ".txt", report, Encoding.UTF8);
                    return 0;
                }
                catch (Exception ex) { File.WriteAllText(args[oi + 1] + ".txt", "FEHLER " + ex, Encoding.UTF8); return 1; }
            }

            try { SetProcessDPIAware(); } catch { }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var f = new MainForm();
            if (args.Length > 0 && File.Exists(args[0])) f.Shown += (o, e) => f.LoadStl(args[0]);
            Application.Run(f);
            return 0;
        }
    }
}
