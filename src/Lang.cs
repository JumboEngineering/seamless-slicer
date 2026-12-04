// Sprache der Oberfläche: Deutsch (Grundtext im Programm) oder Englisch (Übersetzung über diese Tabelle)
using System.Collections.Generic;

namespace SeamlessSlicer
{
    public static class L10n
    {
        /// <summary>true = Englisch, false = Deutsch</summary>
        public static bool En;

        /// <summary>Text in der eingestellten Sprache; der deutsche Text ist zugleich der Schlüssel</summary>
        public static string T(string de)
        {
            if (!En || de == null) return de;
            string e;
            return Map.TryGetValue(de, out e) ? e : de;
        }

        /// <summary>Formatierter Text (deutsche Vorlage mit {0}, {1}, … als Schlüssel)</summary>
        public static string F(string deFormat, params object[] args) { return string.Format(T(deFormat), args); }

        public static IEnumerable<KeyValuePair<string, string>> Entries { get { return Map; } }

        static readonly Dictionary<string, string> Map = new Dictionary<string, string>
        {
            // ---- Einstellungen
            { "Modell", "Model" },
            { "Skalierung", "Scale" },
            { "Kurvenauflösung", "Curve resolution" },
            { "Winkel je Schritt beim Nachbilden runder Bögen (0 = aus, Facetten wie in der Datei)", "Angle per step when rebuilding round arcs (0 = off, facets as in the file)" },
            { "Kreuzrippen", "Cross ribs" },
            { "Schalenmodus", "Shell mode" },
            { "Schalenmodus einschalten", "Enable shell mode" },
            { "Löcher nur aussparen (keine Lochwand)", "Holes as cutouts only (no hole wall)" },
            { "Querrippen laufen von vorne bis hinten durch und enden am Loch; das Loch bekommt keine eigene Wand",
              "Cross ribs run through from front to back and end at the hole; the hole gets no wall of its own" },
            { "Rippen leichter", "Lighter ribs" },
            { "Zwischen den Kreuzungen kürzen (0 = aus, 100 = bis zur Mindesttiefe)", "Shorten between crossings (0 = off, 100 = down to the minimum depth)" },
            { "Wachstumswinkel der Rippen", "Rib growth angle" },
            { "Winkel zur Senkrechten", "Angle from vertical" },
            { "Mindesttiefe der Rippen", "Minimum rib depth" },
            { "ab Wand (0 = Rippe verschwindet ganz)", "from the wall (0 = rib vanishes completely)" },
            { "Verbindungen zwischen zwei Kreuzungen", "Connections between two crossings" },
            { "Anzahl (0 = keine)", "Count (0 = none)" },
            { "Mehrere Teile mit Opferbrücke verbinden", "Connect separate parts with a sacrificial bridge" },
            { "{0} Schichten bestehen aus mehreren getrennten Teilen – sie werden mit einer Opferbrücke verbunden (nach dem Druck abtrennen).",
              "{0} layers consist of several separate parts – they are joined with a sacrificial bridge (cut it off after printing)." },
            { "Querrippen rechtwinklig zur Mittellinie der Form (für Flügel, Leitwerke, Ruder). Rippenabstand (hier entlang der Mittellinie), Rippenwinkel und „Rippen in der Mitte überlappen“ aus „Kreuzrippen“ gelten auch hier.\n" +
              "Leichtere Rippen: Die beiden Hälften verbinden sich nur noch an den Kreuzungen (dort weiter überlappend). Danach werden sie kürzer – 100 % bis hinunter zur Mindesttiefe, 50 % halb so weit – und wachsen bis zur nächsten Kreuzung im Wachstumswinkel nach.",
              "Ribs at right angles to the center line of the shape (for wings, tails, rudders). Rib spacing (measured along the center line here), rib angle and “Overlap ribs in the middle” from “Cross ribs” apply here too.\n" +
              "Lighter ribs: the two halves only connect at the crossings (still overlapping there). Afterwards they get shorter – 100 % down to the minimum depth, 50 % half way – and regrow at the growth angle until the next crossing." },
            { "Rippentiefe nach innen", "Rib depth inward" },
            { "0 = keine Rippen", "0 = no ribs" },
            { "Rippenabstand", "Rib spacing" },
            { "normal entlang der Wand, im Schalenmodus entlang der Mittellinie", "normally along the wall, in shell mode along the center line" },
            { "Rippenwinkel", "Rib angle" },
            { "Max. Überhang beim Rippenwachstum", "Max. overhang while ribs grow" },
            { "Rippen in Ecken über die Winkelhalbierende", "Ribs in corners may cross the bisector" },
            { "Rippenzahl an Umfang anpassen (2 → 1)", "Adapt rib count to perimeter (2 → 1)" },
            { "Rippen in der Mitte überlappen", "Overlap ribs in the middle" },
            { "Treffpunkt innen/außen versetzen", "Offset inner/outer meeting point" },
            { "in % des Abstands zwischen den Wänden", "in % of the gap between the walls" },
            { "Eigene Rippen an der Innenwand", "Own ribs on the inner wall" },
            { "Spalt innen/außen verschweißen bis", "Weld inner/outer gap up to" },
            { "0 = aus", "0 = off" },
            { "Schichten", "Layers" },
            { "Schichthöhe", "Layer height" },
            { "Erste Schicht", "First layer" },
            { "Wandstärke", "Wall width" },
            { "Rippe je Zug", "Rib line width" },
            { "Breite eines Zuges – eine Rippe besteht aus 2 Zügen", "Width of one line – a rib consists of 2 lines" },
            { "Fluss", "Flow" },
            { "Deckelschichten", "Top layers" },
            { "0 = oben offen", "0 = open at the top" },
            { "Bodenschichten", "Bottom layers" },
            { "0 = unten offen", "0 = open at the bottom" },
            { "Linien", "Lines" },
            { "Geschwindigkeit & Temperatur", "Speed & temperature" },
            { "Außenwand", "Outer wall" },
            { "Rippen", "Ribs" },
            { "Boden-Füllung", "Bottom infill" },
            { "Leerfahrten", "Travel" },
            { "Beschleunigung", "Acceleration" },
            { "0 = Einstellung des Druckers", "0 = printer setting" },
            { "Max. Volumenstrom", "Max. volumetric flow" },
            { "Min. Schichtzeit", "Min. layer time" },
            { "Rückzug", "Retraction" },
            { "Düse", "Nozzle" },
            { "Bett", "Bed" },
            { "Lüfter ab Schicht 3", "Fan from layer 3" },
            { "Drucker", "Printer" },
            { "Düsen-Ø", "Nozzle Ø" },
            { "Wird in den G-Code-Kopf geschrieben (z. B. für Drucker-Display / Düsenprüfung)", "Written to the G-code header (e.g. for printer display / nozzle check)" },
            { "Filament-Ø", "Filament Ø" },
            { "Materialdichte", "Material density" },
            { "PLA 1,24", "PLA 1.24" },
            { "Bett X", "Bed X" },
            { "Bett Y", "Bed Y" },
            { "Max. Höhe Z", "Max. height Z" },

            // ---- Fenster
            { "Einstellungen", "Settings" },
            { "Start-/End-G-Code", "Start/end G-code" },
            { "Start-G-Code (Platzhalter {NOZZLE}, {BED}):", "Start G-code (placeholders {NOZZLE}, {BED}):" },
            { "End-G-Code:", "End G-code:" },
            { "Modell öffnen…", "Open model…" },
            { "G-Code speichern…", "Save G-code…" },
            { "Dunkelmodus", "Dark mode" },
            { "STL- oder STEP-Datei hierher ziehen oder „Modell öffnen…“ klicken.", "Drag an STL or STEP file here or click “Open model…”." },
            { "Rot: Wand · Gelb: Rippen · Grün: Boden/Deckel · Blau: Brim", "Red: wall · Yellow: ribs · Green: bottom/top · Blue: brim" },
            { "Druckzeit: –", "Print time: –" },
            { "Gewicht: –", "Weight: –" },
            { "Druckzeit: {0} h {1:00} min", "Print time: {0} h {1:00} min" },
            { "Gewicht: {0:0.0} g", "Weight: {0:0.0} g" },
            { "Wände {0:0.0} g · Rippen {1:0.0} g\nBoden/Deckel {2:0.0} g · Brim {3:0.0} g", "Walls {0:0.0} g · Ribs {1:0.0} g\nBottom/top {2:0.0} g · Brim {3:0.0} g" },
            { "{0} – {1} Schichten · {2} Rippen je Richtung", "{0} – {1} layers · {2} ribs per direction" },
            { "STEP wird umgewandelt (über Bambu Studio)…", "Converting STEP (via Bambu Studio)…" },
            { "{0}: {1:N0} Dreiecke, {2:0.#} × {3:0.#} × {4:0.#} mm", "{0}: {1:N0} triangles, {2:0.#} × {3:0.#} × {4:0.#} mm" },
            { "Laden fehlgeschlagen.", "Loading failed." },
            { "Datei konnte nicht geladen werden:\n{0}", "The file could not be loaded:\n{0}" },
            { "Fehler", "Error" },
            { "Slicen… {0} %", "Slicing… {0} %" },
            { "Fehler beim Slicen.", "Slicing failed." },
            { "3D-Modelle (*.stl;*.step;*.stp)|*.stl;*.step;*.stp|STL (*.stl)|*.stl|STEP (*.step;*.stp)|*.step;*.stp|Alle Dateien|*.*",
              "3D models (*.stl;*.step;*.stp)|*.stl;*.step;*.stp|STL (*.stl)|*.stl|STEP (*.step;*.stp)|*.step;*.stp|All files|*.*" },
            { "Gespeichert: {0}", "Saved: {0}" },
            { "Der G-Code ist vollständig auf {0} übertragen.\n\nLaufwerk jetzt sicher entfernen?", "The G-code has been completely written to {0}.\n\nSafely remove the drive now?" },
            { "Hardware sicher entfernen", "Safely remove hardware" },
            { "Gespeichert, {0} kann jetzt entfernt werden.", "Saved, {0} can now be removed." },
            { "Das Laufwerk {0} kann jetzt sicher entfernt werden.", "The drive {0} can now be safely removed." },
            { "Das Laufwerk {0} konnte nicht ausgeworfen werden.\n{1}\n\nBitte Explorer-Fenster des Laufwerks schließen und erneut versuchen oder über die Taskleiste entfernen.",
              "The drive {0} could not be ejected.\n{1}\n\nPlease close any Explorer windows of the drive and try again, or remove it via the taskbar." },
            { "Schicht {0}/{1} · Z {2:0.00} mm · {3}", "Layer {0}/{1} · Z {2:0.00} mm · {3}" },
            { "{0} Rippen", "{0} ribs" },
            { "Deckel", "Top" },
            { "Boden", "Bottom" },
            { "STL- oder STEP-Datei hierher ziehen", "Drag an STL or STEP file here" },
            { "Schichtansicht (Draufsicht)", "Layer view (top)" },
            { "Kategorien per Klick auf die Überschrift ein- und ausklappen.\n\n" +
              "Rippen ragen von der Außenwand nach innen und kreuzen sich diagonal (Rautenmuster). " +
              "Die Spitze berührt die gegenüberliegende Wand nicht – wo es zu eng ist, wird die Rippe gekürzt oder weggelassen. In Ecken laufen die Rippen über die Winkelhalbierende, bis sie die Rippen der anderen Wand berühren, und verschweißen dort.",
              "Click a heading to collapse or expand its category.\n\n" +
              "Ribs reach inward from the outer wall and cross each other diagonally (diamond pattern). " +
              "The tip does not touch the opposite wall – where it is too tight, the rib is shortened or left out. In corners the ribs run past the bisector until they touch the ribs of the other wall and weld there." },

            // ---- 3D-Ansicht
            { "Links ziehen: drehen · Mausrad: zoomen · Rechts ziehen: verschieben · Doppelklick: zurück · Tasten 0–6: Ansichten",
              "Left drag: rotate · Wheel: zoom · Right drag: pan · Double-click: reset · Keys 0–6: views" },
            { "Ziehen: drehen · Rad: zoomen · Rechts: verschieben · 0–6: Ansichten", "Drag: rotate · Wheel: zoom · Right: pan · 0–6: views" },
            { "3D-Ansicht nicht verfügbar (OpenGL: {0})", "3D view not available (OpenGL: {0})" },

            // ---- Hinweise des Slicers
            { "Keine Kontur gefunden – ist die STL leer oder flach?", "No outline found – is the STL empty or flat?" },
            { "Kein Deckel: Das Teil endet oben in einer Spitze, die Wand schließt sich dort von selbst.", "No top: the part ends in a point, the wall closes by itself there." },
            { "Schalenmodus: {0} Spiral-Schichten sind nicht länglich genug für eine durchgehende Mittellinie (bei Löchern: zu wenig Platz zwischen den Löchern) – dort werden normale Kreuzrippen gedruckt.",
              "Shell mode: {0} spiral layers are not elongated enough for a continuous center line (with holes: too little room between the holes) – normal cross ribs are printed there." },
            { "{0} Schichten bestehen aus mehreren getrennten Teilen. Im Vasenmodus wird nur das größte Teil (mit seinen Löchern) gedruckt.",
              "{0} layers consist of several separate parts. In vase mode only the largest part (with its holes) is printed." },
            { "{0} Schichten mit Loch haben keine verbindende Rippe: Die Rippentiefe reicht nicht bis zur Mitte zwischen Außen- und Lochwand. Rippentiefe auf mindestens den halben Wandabstand erhöhen.",
              "{0} layers with a hole have no connecting rib: the rib depth does not reach the middle between outer and hole wall. Increase the rib depth to at least half the wall distance." },
            { "{0} Spiral-Schichten haben keine Rippe (Teil dort zu schmal für die Rippentiefe).", "{0} spiral layers have no rib (the part is too narrow there for the rib depth)." },
            { "Das Teil ragt über das Druckbett hinaus.", "The part extends beyond the print bed." },
            { "Das Teil ist höher als der Bauraum.", "The part is taller than the build volume." },
            { "Schichthöhe ist größer als 85 % des Düsen-Ø.", "Layer height is greater than 85% of the nozzle diameter." },
            { "Wandstärke ist kleiner als 75 % des Düsen-Ø.", "Wall width is smaller than 75% of the nozzle diameter." },

            // ---- Fehlermeldungen beim Laden / Auswerfen
            { "Die STL-Datei enthält keine Dreiecke.", "The STL file contains no triangles." },
            { "Für STEP-Dateien wird Bambu Studio benötigt (kostenlos, bambulab.com).\nEs wurde nicht unter \"C:\\Program Files\\Bambu Studio\" gefunden.\n\nAlternativ die Datei im CAD-Programm als STL exportieren.",
              "STEP files need Bambu Studio (free, bambulab.com).\nIt was not found under \"C:\\Program Files\\Bambu Studio\".\n\nAlternatively, export the file as STL from your CAD program." },
            { "Die STEP-Umwandlung hat zu lange gedauert.", "The STEP conversion took too long." },
            { "Bambu Studio konnte die STEP-Datei nicht umwandeln.\n{0}", "Bambu Studio could not convert the STEP file.\n{0}" },
            { "Laufwerk lässt sich nicht öffnen (Fehler {0}).", "The drive cannot be opened (error {0})." },
            { "Das Laufwerk wird noch von einem anderen Programm verwendet (z. B. ein offenes Explorer-Fenster).", "The drive is still in use by another program (e.g. an open Explorer window)." },
            { "Abmelden fehlgeschlagen.", "Dismount failed." },
            { "Auswerfen fehlgeschlagen.", "Eject failed." },
        };
    }
}
