// Exact settings schema matching src/MainForm.cs (DefineSettings) + SeamlessSlicer.ini compatibility

export const BAMBU_PRINTERS = [
  { value: 'none',   label: 'Keiner (Standard G-Code)', short: '' },
  { value: 'a1m',    label: 'Bambu Lab A1 mini',        short: 'A1 mini', bedX: 180, bedY: 180, bedZ: 180 },
  { value: 'a1',     label: 'Bambu Lab A1',             short: 'A1',      bedX: 256, bedY: 256, bedZ: 256 },
  { value: 'p1p',    label: 'Bambu Lab P1P',            short: 'P1P',     bedX: 256, bedY: 256, bedZ: 256 },
  { value: 'p1s',    label: 'Bambu Lab P1S',            short: 'P1S',     bedX: 256, bedY: 256, bedZ: 256 },
  { value: 'p2s',    label: 'Bambu Lab P2S',            short: 'P2S',     bedX: 256, bedY: 256, bedZ: 256 },
  { value: 'x1c',    label: 'Bambu Lab X1 Carbon',      short: 'X1C',     bedX: 256, bedY: 256, bedZ: 256 },
  { value: 'x1e',    label: 'Bambu Lab X1E',            short: 'X1E',     bedX: 256, bedY: 256, bedZ: 256 },
  { value: 'h2s',    label: 'Bambu Lab H2S',            short: 'H2S',     bedX: 340, bedY: 320, bedZ: 340 },
  { value: 'h2d',    label: 'Bambu Lab H2D',            short: 'H2D',     bedX: 350, bedY: 320, bedZ: 325 },
  { value: 'h3c',    label: 'Bambu Lab H3C',            short: 'H3C',     bedX: 330, bedY: 320, bedZ: 325 },
  { value: 'custom', label: 'Eigene Vorlage (.gcode.3mf)…', short: 'Vorlage' },
];

export const BAMBU_PLATES = [
  { value: 'textured_pei', label: 'Textured PEI Plate' },
  { value: 'smooth_pei',   label: 'Smooth PEI / High Temp' },
  { value: 'cool_plate',   label: 'Cool Plate / SuperTack' },
  { value: 'eng_plate',    label: 'Engineering Plate' },
];

export const BAMBU_MATERIALS = [
  { value: 'PLA',    label: 'PLA',    density: 1.24, nozzleT: 215, bedT: 60,  flow: 100 },
  { value: 'LW-PLA', label: 'LW-PLA', density: 1.24, nozzleT: 260, bedT: 60,  flow: 50  },
  { value: 'PETG',   label: 'PETG',   density: 1.27, nozzleT: 245, bedT: 75,  flow: 100 },
  { value: 'ABS',    label: 'ABS',    density: 1.04, nozzleT: 260, bedT: 100, flow: 100 },
  { value: 'ASA',    label: 'ASA',    density: 1.07, nozzleT: 260, bedT: 100, flow: 100 },
  { value: 'TPU',    label: 'TPU',    density: 1.21, nozzleT: 225, bedT: 40,  flow: 100 },
];

export const SETTINGS_SCHEMA = [
  { type: 'cat', key: 'Modell', label: 'Modell' },
  { type: 'num', key: 'Scale', label: 'Skalierung', unit: '%', min: 1, max: 1000, dec: 0, inc: 5 },
  { type: 'num', key: 'ArcRes', label: 'Kurvenauflösung', unit: '°', tip: 'Winkel je Schritt beim Nachbilden runder Bögen (0 = aus, Facetten wie in der Datei)', min: 0, max: 15, dec: 1, inc: 0.5 },
  { type: 'bool', key: 'IslandBridge', label: 'Mehrere Teile mit Opferbrücke verbinden' },

  { type: 'cat', key: 'Kreuzrippen', label: 'Kreuzrippen' },
  { type: 'num', key: 'RibDepth', label: 'Rippentiefe nach innen', unit: 'mm', tip: '0 = keine Rippen', min: 0, max: 50, dec: 1, inc: 0.5 },
  { type: 'num', key: 'RibSpacing', label: 'Rippenabstand', unit: 'mm', tip: 'normal entlang der Wand, im Schalenmodus entlang der Mittellinie', min: 3, max: 200, dec: 1, inc: 1 },
  { type: 'num', key: 'RibAngle', label: 'Rippenwinkel', unit: '°', tip: 'Winkel zur Senkrechten', min: 0, max: 75, dec: 0, inc: 5 },
  { type: 'num', key: 'MaxOverhang', label: 'Max. Überhang beim Rippenwachstum', unit: '°', min: 10, max: 80, dec: 0, inc: 5 },
  { type: 'bool', key: 'CornerCross', label: 'Rippen in Ecken über die Winkelhalbierende' },
  { type: 'bool', key: 'AdaptRibCount', label: 'Rippenzahl an Umfang anpassen (2 → 1)' },
  { type: 'bool', key: 'KissStagger', label: 'Rippen in der Mitte überlappen' },
  { type: 'num', key: 'KissShift', label: 'Treffpunkt innen/außen versetzen', unit: '%', tip: 'in % des Abstands zwischen den Wänden', min: 0, max: 80, dec: 0, inc: 5 },
  { type: 'bool', key: 'InnerRibs', label: 'Eigene Rippen an der Innenwand' },
  { type: 'num', key: 'NearGap', label: 'Spalt innen/außen verschweißen bis', unit: 'mm', tip: '0 = aus', min: 0, max: 10, dec: 1, inc: 0.5 },

  { type: 'cat', key: 'Schalenmodus', label: 'Schalenmodus' },
  { type: 'bool', key: 'Shell', label: 'Schalenmodus einschalten' },
  { type: 'bool', key: 'ShellHoleCut', label: 'Löcher nur aussparen (keine Lochwand)', tip: 'Querrippen laufen von vorne bis hinten durch und enden am Loch; das Loch bekommt keine eigene Wand' },
  { type: 'num', key: 'ShellGrowAngle', label: 'Wachstumswinkel der Rippen', unit: '°', tip: 'Winkel zur Senkrechten', min: 10, max: 80, dec: 0, inc: 5 },
  { type: 'num', key: 'ShellLight', label: 'Rippen leichter', unit: '%', tip: 'Zwischen den Kreuzungen kürzen (0 = aus, 100 = bis zur Mindesttiefe)', min: 0, max: 100, dec: 0, inc: 5 },
  { type: 'num', key: 'ShellMinDepth', label: 'Mindesttiefe der Rippen', unit: 'mm', tip: 'ab Wand (0 = Rippe verschwindet ganz)', min: 0, max: 20, dec: 1, inc: 0.1 },
  { type: 'num', key: 'ShellMidLink', label: 'Verbindungen zwischen zwei Kreuzungen', unit: '', tip: 'Anzahl (0 = keine)', min: 0, max: 10, dec: 0, inc: 1 },
  {
    type: 'note',
    label: 'Querrippen rechtwinklig zur Mittellinie der Form (für Flügel, Leitwerke, Ruder). Rippenabstand (hier entlang der Mittellinie), Rippenwinkel und „Rippen in der Mitte überlappen“ aus „Kreuzrippen“ gelten auch hier.\n' +
      'Leichtere Rippen: Die beiden Hälften verbinden sich nur noch an den Kreuzungen (dort weiter überlappend). Danach werden sie kürzer – 100 % bis hinunter zur Mindesttiefe, 50 % halb so weit – und wachsen bis zur nächsten Kreuzung im Wachstumswinkel nach.'
  },

  { type: 'cat', key: 'Schichten', label: 'Schichten' },
  { type: 'num', key: 'LayerH', label: 'Schichthöhe', unit: 'mm', min: 0.05, max: 0.8, dec: 2, inc: 0.02 },
  { type: 'num', key: 'FirstH', label: 'Erste Schicht', unit: 'mm', min: 0.05, max: 0.8, dec: 2, inc: 0.01 },
  { type: 'num', key: 'WallW', label: 'Wandstärke', unit: 'mm', min: 0.15, max: 2.0, dec: 2, inc: 0.05 },
  { type: 'num', key: 'RibW', label: 'Rippe je Zug', unit: 'mm', tip: 'Breite eines Zuges – eine Rippe besteht aus 2 Zügen', min: 0.15, max: 2.0, dec: 2, inc: 0.05 },
  { type: 'num', key: 'Flow', label: 'Fluss', unit: '%', min: 50, max: 150, dec: 0, inc: 1 },
  { type: 'num', key: 'TopLayers', label: 'Deckelschichten', unit: 'Schichten', tip: '0 = oben offen', min: 0, max: 20, dec: 0, inc: 1 },
  { type: 'num', key: 'BottomLayers', label: 'Bodenschichten', unit: 'Schichten', tip: '0 = unten offen', min: 0, max: 20, dec: 0, inc: 1 },
  { type: 'num', key: 'Brim', label: 'Brim', unit: 'Linien', min: 0, max: 40, dec: 0, inc: 1 },

  { type: 'cat', key: 'Geschwindigkeit & Temperatur', label: 'Geschwindigkeit & Temperatur' },
  { type: 'num', key: 'Speed2', label: 'Außenwand', unit: 'mm/s', min: 5, max: 300, dec: 0, inc: 5 },
  { type: 'num', key: 'RibSpeed', label: 'Rippen', unit: 'mm/s', min: 5, max: 300, dec: 0, inc: 5 },
  { type: 'num', key: 'InfillSpeed', label: 'Boden-Füllung', unit: 'mm/s', min: 5, max: 300, dec: 0, inc: 5 },
  { type: 'num', key: 'FirstSpeed2', label: 'Erste Schicht', unit: 'mm/s', min: 5, max: 100, dec: 0, inc: 1 },
  { type: 'num', key: 'TravelSpeed', label: 'Leerfahrten', unit: 'mm/s', min: 20, max: 500, dec: 0, inc: 10 },
  { type: 'num', key: 'Accel', label: 'Beschleunigung', unit: 'mm/s²', tip: '0 = Einstellung des Druckers', min: 0, max: 20000, dec: 0, inc: 100 },
  { type: 'num', key: 'MaxFlow', label: 'Max. Volumenstrom', unit: 'mm³/s', tip: '0 = aus', min: 0, max: 50, dec: 1, inc: 0.5 },
  { type: 'num', key: 'MinLayerTime', label: 'Min. Schichtzeit', unit: 's', min: 0, max: 60, dec: 0, inc: 1 },
  { type: 'num', key: 'Retract', label: 'Rückzug', unit: 'mm', min: 0, max: 10, dec: 1, inc: 0.1 },
  { type: 'num', key: 'NozzleT', label: 'Düse', unit: '°C', min: 150, max: 300, dec: 0, inc: 5 },
  { type: 'num', key: 'BedT', label: 'Bett', unit: '°C', min: 0, max: 120, dec: 0, inc: 5 },
  { type: 'num', key: 'Fan', label: 'Lüfter ab Schicht 3', unit: '%', min: 0, max: 100, dec: 0, inc: 5 },

  { type: 'cat', key: 'Drucker', label: 'Drucker' },
  { type: 'select', key: 'BambuPrinter', label: 'Bambu-Drucker', options: BAMBU_PRINTERS, tip: 'Wählt ein eingebautes Bambu-Lab-Profil für direkten .gcode.3mf-Export (oder eigene Vorlage)' },
  { type: 'select', key: 'BambuPlate', label: 'Bauplatte', options: BAMBU_PLATES, tip: 'Bauplatte für Bambu-Start-G-Code (z. B. Z-Offset bei Textured PEI)' },
  { type: 'select', key: 'BambuMaterial', label: 'Material', options: BAMBU_MATERIALS, tip: 'Filamenttyp – setzt generische Temperaturen, Fluss (LW-PLA: 50 %), Materialdichte sowie Bambu-AMS- & Lüfterprofil' },
  { type: 'num', key: 'NozzleDia', label: 'Düsen-Ø', unit: 'mm', tip: 'Wird in den G-Code-Kopf geschrieben (z. B. für Drucker-Display / Düsenprüfung)', min: 0.1, max: 2.0, dec: 2, inc: 0.05 },
  { type: 'num', key: 'FilDia', label: 'Filament-Ø', unit: 'mm', min: 1, max: 3, dec: 2, inc: 0.01 },
  { type: 'num', key: 'Density', label: 'Materialdichte', unit: 'g/cm³', tip: 'PLA 1,24', min: 0.5, max: 3, dec: 2, inc: 0.01 },
  { type: 'num', key: 'BedX', label: 'Bett X', unit: 'mm', min: 50, max: 1000, dec: 0, inc: 10 },
  { type: 'num', key: 'BedY', label: 'Bett Y', unit: 'mm', min: 50, max: 1000, dec: 0, inc: 10 },
  { type: 'num', key: 'BedZ', label: 'Max. Höhe Z', unit: 'mm', min: 50, max: 1000, dec: 0, inc: 10 },
];

export const DEFAULT_COLLAPSED = new Set();

// Extra UI strings specific to the Web App (merged on top of Lang.cs dictionary from WASM)
export const WEB_L10N_EN = {
  'Modell öffnen…': 'Open model…',
  'G-Code speichern…': 'Save G-code…',
  'Einstellungen': 'Settings',
  'Start-/End-G-Code': 'Start/end G-code',
  'Dunkelmodus': 'Dark mode',
  'Außenwand': 'Outer wall',
  'Rippen': 'Ribs',
  'Boden-Füllung': 'Bottom infill',
  'Druckzeit: –': 'Print time: –',
  'Gewicht: –': 'Weight: –',
  'STL- oder STEP-Datei hierher ziehen': 'Drag an STL or STEP file here',
  'Ziehen: drehen · Rad: zoomen · Rechts: verschieben · 0–6: Ansichten': 'Drag: rotate · Wheel: zoom · Right: pan · 0–6: views',
  'Slicer-Engine wird geladen…': 'Loading slicer engine…',
  'Bereit – STL- oder STEP-Datei hierher ziehen, öffnen oder Beispielmodell wählen.': 'Ready – drag an STL or STEP file here, open one, or choose a sample model.',
  'STEP wird im Browser umgewandelt (Open CASCADE)…': 'Converting STEP in browser (Open CASCADE)…',
  'STEP-Umwandler wird geladen…': 'Loading STEP converter…',
  'Beispielmodell…': 'Sample model…',
  'Hohler Tropfen (Innenwand)': 'Hollow teardrop (inner wall)',
  'Sechseck mit Loch (Ring-Modus)': 'Hexagon with hole (ring mode)',
  'Wellenvase (Schalenmodus)': 'Wavy vase (shell mode)',
  'Tragfläche (Schalenmodus)': 'Wing section (shell mode)',
  'Info & Windows .exe': 'Info & Windows .exe',
  'Impressum': 'Imprint',
  'Standardwerte': 'Defaults',
  'INI laden': 'Load .ini',
  'INI speichern': 'Save .ini',
  'Bambu .3mf': 'Bambu .3mf',
  'Bambu .3mf speichern…': 'Save Bambu .3mf…',
  'Bambu-Drucker': 'Bambu printer',
  'Bauplatte': 'Build plate',
  'Material': 'Material',
  'Keiner (Standard G-Code)': 'None (Standard G-code)',
  'Eigene Vorlage (.gcode.3mf)…': 'Custom template (.gcode.3mf)…',
  'Bambu Lab Export (.gcode.3mf)': 'Bambu Lab Export (.gcode.3mf)',
  'Drucker wählen – direkt druckbereit für Bambu Studio (WLAN & AMS):': 'Select your printer – ready to print in Bambu Studio (Wi-Fi & AMS):',
  'Wählt ein eingebautes Bambu-Lab-Profil für direkten .gcode.3mf-Export (oder eigene Vorlage)': 'Selects a built-in Bambu Lab profile for direct .gcode.3mf export (or custom template)',
  'Bauplatte für Bambu-Start-G-Code (z. B. Z-Offset bei Textured PEI)': 'Build plate for Bambu start G-code (e.g. Z-offset on Textured PEI)',
  'Filamenttyp – setzt generische Temperaturen, Fluss (LW-PLA: 50 %), Materialdichte sowie Bambu-AMS- & Lüfterprofil': 'Filament type – sets generic temperatures, flow (LW-PLA: 50%), density, plus Bambu AMS & fan profile',
  'Alternativ: Eigene .gcode.3mf-Vorlage aus Bambu Studio': 'Alternative: Custom .gcode.3mf template from Bambu Studio',
  'Für eigene Start-G-Codes oder zukünftige Modelle kannst du weiterhin eine geslicete .gcode.3mf aus Bambu Studio laden (oder einfach ins Fenster ziehen).': 'For custom start G-codes or future models, you can still load a sliced .gcode.3mf from Bambu Studio (or drag it into the window).',
  'Bambu-Profil aktiv: {0} ({1}×{2}×{3} mm)': 'Bambu profile active: {0} ({1}×{2}×{3} mm)',
  'Bambu-Drucker-Vorlage (.gcode.3mf)': 'Bambu Printer Template (.gcode.3mf)',
  'So druckst du direkt per WLAN & AMS über Bambu Studio:': 'How to print directly via Wi-Fi & AMS in Bambu Studio:',
  '1. In Bambu Studio irgendein kleines Teil (z. B. einen Würfel) mit deinem Drucker, deiner Bauplatte und deinem Filament slicen.': '1. In Bambu Studio, slice any small part (e.g. a cube) with your printer, build plate, and filament.',
  '2. Datei → Exportieren → „Geslicete Platte exportieren“ (.gcode.3mf) wählen.': '2. Choose File → Export → “Export plate sliced file” (.gcode.3mf).',
  '3. Diese Datei hier auswählen (oder einfach ins Fenster ziehen) – dein Browser merkt sie sich lokal.': '3. Select that file here (or drag it anywhere into the window) – your browser saves it locally.',
  '4. Danach auf „Bambu .3mf speichern…“ klicken und die Datei in Bambu Studio direkt an deinen Drucker senden!': '4. Then click “Save Bambu .3mf…” and open the file in Bambu Studio to print via Wi-Fi!',
  'Vorlage auswählen (.gcode.3mf)…': 'Choose template (.gcode.3mf)…',
  'Vorlage wechseln…': 'Change template…',
  'Vorlage entfernen': 'Remove template',
  'Schließen': 'Close',
  'Aktive Vorlage:': 'Active template:',
  'Bambu-Vorlage aktiv: {0} ({1}×{2}×{3} mm)': 'Bambu template active: {0} ({1}×{2}×{3} mm)',
  'Bambu-Vorlage entfernt.': 'Bambu template removed.',
  'Bambu-Vorlage konnte nicht geladen werden:': 'Could not load Bambu template:',
  'Datei zum Slicen ablegen (.stl, .step, .stp, .gcode.3mf, .ini)': 'Drop file to slice or load (.stl, .step, .stp, .gcode.3mf, .ini)',
  'Alles läuft 100 % lokal in deinem Browser – keine Dateien werden hochgeladen.': 'Everything runs 100% locally in your browser – no files are uploaded.',
  'Datei zum Slicen ablegen (.stl, .step, .stp, .ini)': 'Drop file to slice (.stl, .step, .stp, .ini)',
  'Beide': 'Split',
  '2D': '2D',
  '3D': '3D',
  'Einstellungen zurücksetzen?': 'Reset all settings to defaults?',
  'Modell konnte nicht geladen werden:': 'Could not load model:',
  'INI geladen.': 'INI loaded.',
  'STEP-Datei konnte nicht eingelesen werden.': 'Could not parse STEP file.',
  '2D: Mausrad zoomen · Ziehen verschieben · Doppelklick zurück': '2D: Wheel zoom · Drag pan · Double-click reset',
};

export function settingsToIni(settings, dark, lang, collapsed) {
  const lines = [];
  for (const item of SETTINGS_SCHEMA) {
    if (item.type === 'num' || item.type === 'bool') {
      const v = settings[item.key];
      if (typeof v === 'number' && Number.isFinite(v)) lines.push(`${item.key}=${v}`);
    } else if (item.type === 'select') {
      const v = settings[item.key];
      if (typeof v === 'string' && v) lines.push(`${item.key}=${v}`);
    }
  }
  lines.push(`Dark=${dark ? 1 : 0}`);
  lines.push(`Lang=${lang}`);
  lines.push(`StartG=${(settings.StartG || '').replace(/\r?\n/g, '\\n')}`);
  lines.push(`EndG=${(settings.EndG || '').replace(/\r?\n/g, '\\n')}`);
  lines.push(`Collapsed=${Array.from(collapsed).join('|')}`);
  return lines.join('\r\n') + '\r\n';
}

export function parseIniInto(text, baseSettings) {
  const next = { ...baseSettings };
  let dark = null;
  let lang = null;
  let collapsed = null;
  let oldShellSp = 0;
  const knownNum = new Set(SETTINGS_SCHEMA.filter(x => x.type === 'num' || x.type === 'bool').map(x => x.key));
  const knownSel = new Map(SETTINGS_SCHEMA.filter(x => x.type === 'select').map(x => [x.key, new Set(x.options.map(o => o.value))]));

  for (const rawLine of text.split(/\r?\n/)) {
    const idx = rawLine.indexOf('=');
    if (idx <= 0) continue;
    const k = rawLine.slice(0, idx).trim();
    const v = rawLine.slice(idx + 1);
    if (k === 'StartG') {
      next.StartG = v.replace(/\\n/g, '\n').replace('M104 S150\nG28', 'M104 S{NOZZLE}\nG28');
      continue;
    }
    if (k === 'EndG') { next.EndG = v.replace(/\\n/g, '\n'); continue; }
    if (k === 'Dark') { dark = v.trim() === '1'; continue; }
    if (k === 'Lang') { lang = v.trim().toLowerCase() === 'en' ? 'en' : 'de'; continue; }
    if (k === 'Collapsed') {
      collapsed = new Set(v.split('|').map(s => s.trim()).filter(Boolean));
      continue;
    }
    if (knownSel.has(k)) {
      const sv = v.trim();
      if (knownSel.get(k).has(sv)) next[k] = sv;
      continue;
    }
    const dv = Number(v.trim());
    if (!Number.isFinite(dv)) continue;
    if (k === 'ShellSpacing') { oldShellSp = dv; continue; }
    if (knownNum.has(k)) next[k] = dv;
  }
  if (oldShellSp > 0 && next.Shell > 0.5) {
    next.RibSpacing = Math.max(3, Math.min(200, oldShellSp));
  }
  return { settings: next, dark, lang, collapsed };
}
