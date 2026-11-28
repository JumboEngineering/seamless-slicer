<p align="center"><img src="docs/img/icon.png" width="88" alt=""></p>
<h1 align="center">Seamless Slicer</h1>
<p align="center"><b>Vasenmodus mit Kreuzrippen</b> – ein Pfad, keine Naht, innen ein Rautenfachwerk.<br>
<sub>Windows 10/11 · keine Installation · STL &amp; STEP · Deutsch/English</sub></p>
<p align="center"><a href="../../releases/latest/download/SeamlessSlicer.exe"><b>Download für Windows</b></a> · <a href="https://jumboengineering.github.io/seamless-slicer/">Projektseite</a> · <a href="#benutzen">Anleitung</a> · <a href="#neu-bauen">Selbst bauen</a> · <a href="../../issues/new/choose">Idee oder Fehler melden</a></p>

![Echte Druckbahnen aus dem Slicer: Flügelprofil mit Holmrohr-Loch und Leichtbau-Rippen, Haut aufgeschnitten – innen ein Rautenfachwerk aus Rippen](docs/img/hero.jpg)

Slict beliebige STL- und STEP-Dateien im Vasenmodus (ein durchgehender Spiralpfad, keine Naht)
und baut dabei **Kreuzrippen** ein: kurze Stege, die von der Außenwand ein Stück nach innen ragen
und über die Höhe diagonal wandern, sodass ein Rautenmuster entsteht.
Die Rippen berühren die gegenüberliegende Wand nicht.

> **English:** Seamless Slicer slices STL/STEP files in vase mode – one continuous spiral, no seam – and builds
> cross ribs into that same path. Layer by layer the ribs move on diagonally and form a diamond lattice inside,
> which makes thin walls stiff. Shell mode is made for wings, tails and rudders. The app speaks German and English;
> the detailed manual below is in German. Ideas and bug reports are welcome as [issues](../../issues/new/choose),
> in German or English.

## Was es kann
- **Kreuzrippen im selben Pfad:** Die Düse fährt von der Wand nach innen und daneben zurück (eine Rippe = 2 Züge).
  Die Rippen wandern im Rippenwinkel in zwei Richtungen – ohne Absetzen, ohne Naht, ohne Stützen.
- **Schalenmodus** für Flügel, Leitwerke und Ruder: Querrippen rechtwinklig zur (nicht gedruckten) Mittellinie,
  die Hälften von Ober- und Unterseite verschweißen in der Mitte. Löcher für Holmrohre lassen sich einfach aussparen.
- **Löcher, Innenwände, mehrere Teile:** eigene Rippen an jeder Lochwand, Ring um ein Loch, Opferbrücke zu weiteren Teilen.
- **Oberfläche wie in Orca:** automatisches Neu-Slicen, Schichtansicht, 3D-Vorschau (OpenGL), Druckzeit und Gewicht,
  Dunkelmodus, Deutsch/English, G-Code direkt auf SD/USB mit sicherem Auswerfen.

| Ecken | Innenwand | Profil im Schalenmodus |
|:---:|:---:|:---:|
| ![Stern mit Rippen in den Ecken](docs/img/g-stern.png) | ![Tropfen mit Innenwand](docs/img/g-tropfen.png) | ![NACA-Profil im Schalenmodus](docs/img/g-naca.png) |
| **Löcher** | **Ring um ein Loch** | **Mehrere Teile** |
| ![Pleuel mit zwei Löchern](docs/img/g-pleuel.png) | ![Sechseck mit großem Loch](docs/img/g-ring.png) | ![Zwei Türme mit Opferbrücke](docs/img/g-tuerme.png) |

<sub>Jedes Bild ist eine Schicht direkt aus dem Slicer: rot die Wand, gelb die Rippen, hellorange die Opferbrücke, lila gestrichelt die Mittellinie.</sub>

![Programmfenster: links die Einstellungen, in der Mitte die Schichtansicht, rechts die 3D-Ansicht](docs/img/app-de-light.png)

## Benutzen
1. `SeamlessSlicer.exe` starten (oder eine STL-Datei auf die .exe ziehen).
2. STL ins Fenster ziehen oder „STL öffnen…“.
3. Einstellungen anpassen (es wird bei jeder Änderung automatisch neu gesliced) → „G-Code speichern…“.

**Einstellungen (links):** aufgebaut wie bei Orca: Kategorie als fette Überschrift mit feiner Linie (Klick klappt sie
ein und aus), darunter Beschriftung links und Eingabefeld rechts, die Einheit steht grau im Feld. Zusätze wie
„0 = aus“ erscheinen als Tooltip, wenn die Maus über Beschriftung oder Feld steht. Werte lassen sich eintippen oder im
Feld mit Pfeiltasten bzw. Mausrad ändern.

**3D-Ansicht (rechts):** zeigt den Druckpfad wie Cura/Orca als Raupen in echter Linienbreite und Schichthöhe
(über die Grafikkarte, OpenGL), bis zur gewählten Schicht. Links ziehen = drehen, rechts ziehen = verschieben,
Mausrad = zur Maus hin zoomen, Doppelklick = zurück zur isometrischen Ansicht. Tasten wie in Orca:
0 isometrisch, 1 oben, 2 unten, 3 vorne, 4 hinten, 5 links, 6 rechts.

**Schichten durchblättern:** senkrechter Regler rechts neben der 3D-Ansicht (oben = höchste Schicht), die Knöpfe ▼ ▲ oder Pfeiltasten ↑/→ = nächste Schicht, ↓/← = vorherige, mit Umschalt je 10 Schichten.
Steht der Cursor in einem Eingabefeld, ändern die Pfeiltasten dort den Wert – ein Klick in eine Ansicht
gibt die Pfeiltasten wieder an die Schichten.

Einstellungen werden beim Schließen in `SeamlessSlicer.ini` neben der .exe gespeichert.

**Oben rechts:** „Dunkelmodus“ schaltet die ganze Oberfläche dunkel (Fenster, Titelleiste, Schicht- und 3D-Ansicht;
die Farben der Bahnen bleiben gleich). Daneben wählt „Deutsch | English“ die Sprache – alle Texte, Hinweise und
Meldungen wechseln sofort. Beides wird in der ini gemerkt. Zahlen folgen weiter dem Windows-Format (z. B. Komma).

### Schalenmodus (Querrippen zur Mittellinie)
Für längliche Querschnitte wie Flügel, Leitwerke oder Ruder. Eigene Kategorie „Schalenmodus“ in den Einstellungen
(Ein/Aus, Wachstum und leichte Rippen). Den **Rippenabstand** gibt es nur einmal (Kategorie „Kreuzrippen“): normal
gilt er entlang der Wand, im Schalenmodus entlang der Mittellinie. Statt Rippen rundum:
- Die **Mittellinie** des Querschnitts (bei einem Profil die Wölbungslinie) wird **nicht gedruckt**. Sie dient nur
  als Richtschnur und ist in der Schichtansicht gestrichelt und durchscheinend lila eingezeichnet.
- Von beiden Seiten der Außenwand laufen **Rippen rechtwinklig zur Mittellinie** bis an sie heran. Dort treffen sie
  die Gegenrippe von der anderen Seite und verschweißen mit ihr. Ist **„Rippen in der Mitte überlappen“** an,
  liegt der Treffpunkt abwechselnd je Schicht um ± die Hälfte von „Treffpunkt versetzen (%)“ des Wandabstands
  über bzw. unter der Mittellinie (versetzte Fugen wie im Mauerwerk); aus = immer genau auf der Mittellinie.
- Die Rippen wandern je Schicht im eingestellten **Rippenwinkel** in zwei Richtungen entlang der Mittellinie.
  Von der Mittelebene aus gesehen entsteht so ein Rautenfachwerk. Der **Rippenabstand** gilt entlang der Mittellinie.
- **Wachstumswinkel der Rippen (°):** wie schnell Rippen im Schalenmodus länger werden dürfen (Winkel zur
  Senkrechten, gilt für neu anwachsende und für nachwachsende leichte Rippen). Flacher = schneller, aber mehr Überhang.
- **Mindesttiefe der Rippen (mm ab Wand):** so weit ragen leichte Rippen zwischen den Kreuzungen mindestens über
  die Wand-Innenseite. „Rippen leichter“ gibt an, wie weit bis dahin gekürzt wird (100 % = bis zur Mindesttiefe,
  50 % = halb so weit). 0 mm und 100 % = die Rippe verschwindet zwischen den Kreuzungen ganz.
- **Verbindungen zwischen zwei Kreuzungen (Anzahl):** so oft treffen sich die Rippenhälften zusätzlich zwischen zwei
  Kreuzungen, gleichmäßig verteilt (Standard 1 = mittig, 0 = nur an den Kreuzungen). Mehr Verbindungen = steifer,
  aber schwerer (NACA-Profil mit 20 mm Abstand, leichter 100 %: 0 → 29,9 g, 1 → 32,8 g, 2 → 34,0 g).
- **Rippen leichter (%):** Die beiden Rippenhälften verbinden sich nur noch an den Kreuzungen: dort und einige
  Schichten danach voll lang und – mit „Rippen in der Mitte überlappen“ – mit wechselndem Treffpunkt. Danach werden
  sie allmählich kürzer (im Wachstumswinkel, kein Steifigkeitssprung) und wachsen bis zur nächsten Kreuzung genauso
  allmählich nach (immer gestützt). NACA-Testprofil bei 50 %: Rippen 24 → 19,7 g.
- Der Spiralstart liegt am dünneren Ende (Profil: Hinterkante), damit keine Rippe darüber wandern muss. Er folgt dem
  Ende höchstens 0,5 mm je Schicht entlang der Wand (jede Verschiebung hinterlässt einen so breiten Streifen mit einer
  Stufe) und weicht Opferbrücken aus.
- Die Richtung der Mittelebene (lange Achse) wird einmal für das ganze Teil bestimmt.
- **Symmetrische Teile** (Box, Canopy): Das Rippenmuster ist auf den Schwerpunkt der Form zentriert. Ist das Teil
  spiegelbildlich (Spiegelebene quer zur Achse), sind es auch die Rippen innen. Kreuzen sich zwei Rippen genau in der
  Mitte und hätten keinen Platz nebeneinander, werden sie zu einer Rippe in der Mitte; müssen zwei dicht beieinander
  liegende Rippen auf eine verringert werden, bleibt auf beiden Seiten die zur Mitte hin. Ist die Kontur einer Schicht
  spiegelbildlich, werden Sonderstellen (Spiralstart, Opferbrücken, Stütze darunter) beidseitig gleich behandelt:
  gleiche Länge für beide Spiegelrippen, ohne Partner entfällt eine Rippe. Spiegelbildlich quer zur Achse (an der
  Mittelebene) sind die Rippen nur ohne „Treffpunkt innen/außen versetzen“ (0 %) – der Versatz legt den Treffpunkt
  bewusst je Schicht zur einen bzw. anderen Seite. Teile mit Löchern (Pleuel) behalten das bisherige Muster.
- **Teile mit Löchern** (z. B. Pleuel, Profil mit Loch): Die Mittellinie und damit die Querrippen gibt es nur **neben
  bzw. zwischen den Löchern**, mit Abstand zu jedem Loch (Rippentiefe + 1,5 Rippenzüge), damit dort die Rippen der
  Innenwand Platz haben. Jeder solche Bereich, in den wenigstens ein Rippenabstand passt, bekommt Querrippen – bei einem
  Profil mit Loch also Nasen- und Endleistenseite. Ein Bereich, der nicht an einem Loch, sondern am Ende der Form endet,
  reicht wie ohne Löcher bis in die Spitze. In der Schichtansicht ist die Mittellinie nur in diesen Bereichen eingezeichnet.
- **Löcher nur aussparen (keine Lochwand)** (Einstellung im Schalenmodus, Standard aus): Die Löcher bekommen in den
  Spiralschichten keine eigene Wand, der Pfad läuft nicht hinein. Die Querrippen gehen wie ohne Loch von vorne bis hinten
  durch und werden nur so weit gekürzt, dass sie nicht ins Loch ragen (Rand der Rippe = Rand des Lochs); was dabei nicht
  mehr über die Wand ragt, entfällt. Das Loch ist so nur eine Aussparung zwischen den Rippenenden (z. B. für ein
  Holmrohr). Boden- und Deckelschichten behalten die Lochwand, damit das Loch dort offen bleibt. Hat die Form neben dem
  Loch keinen Platz für Querrippen (Rohr, Doppelloch), wird wie ohne die Einstellung gesliced.
  Um die Löcher herum wird wie im Normalmodus gedruckt: Außenrippen, eigene Rippen der Lochwand und Gegenrippen, die
  sich mittig verschweißen; das Loch wird über eine Rippe angefahren. Außenrippen am Rand des Querrippen-Bereichs werden
  bis an die erste Querrippe gekürzt und verschweißen mit ihr. Liegen die Löcher so dicht, dass dazwischen nicht
  einmal ein Rippenabstand Platz hat, bekommt die Schicht ganz normale Kreuzrippen.
- **Ring um ein Loch** (z. B. Sechseck mit großem Loch, Rohr): Hat die Schicht genau ein Loch und keine Länge für
  Querrippen zu einer Achse, läuft die Mittellinie als **geschlossene Schleife um das Loch** – überall gleich weit von
  Außen- und Lochwand. Die Rippen stehen rechtwinklig auf ihr, die eine Hälfte kommt von der Außenwand, die andere
  von der Lochwand, und sie wandern in beiden Richtungen rundum (Rautenmuster). Der Rippenabstand wird so angepasst,
  dass eine ganze Zahl Rippen herumpasst. Das Loch wird über einen **Kanal** (zwei Stege) angefahren, der eine der
  Rippenverbindungen ersetzt und mit ihr von Schicht zu Schicht weiterwandert – die Verbindung von Außen- zu Lochwand
  liegt also nicht immer an derselben Stelle. Diese Verbindung ist immer voll durchgehend (kein „Rippen leichter“),
  die Gegenrippen kreuzen sie wie jede andere Rippe direkt daneben. Der Spiralstart liegt am Kanal und wandert mit. Voraussetzung: Von der Lochmitte
  aus trifft jeder Strahl genau einmal die Lochwand und dann die Außenwand. Mit weiteren getrennten Teilen
  (Opferbrücke) gibt es dort normale Kreuzrippen.
- Schichten ohne durchgehende Mittellinie (Form nicht länglich, verzweigt, sehr klein) bekommen automatisch normale
  Kreuzrippen. Das Programm meldet, wie viele Schichten das sind.

### Einige Einstellungen
- **Kurvenauflösung (° je Schritt):** Kurven aus den Dreiecken der STL/STEP werden wieder als runde Bögen
  nachgebildet und in so feinen Winkelschritten abgefahren (Standard 1°, 0 = Facetten wie in der Datei).
  Echte Ecken (Knick über 30°) und lange gerade Kanten bleiben unverändert.
- **Rippenzahl an Umfang anpassen:** Wird der Umfang nach oben deutlich kleiner (Konus, Pyramide), legen sich
  an einer Kreuzung je zwei Rippen einer Richtung zu einer zusammen (wird er größer, teilt sich eine Rippe).
  Der Rippenabstand bleibt so ungefähr gleich. Der Rippenwinkel bleibt auf jeder Höhe der eingestellte.
- **Deckelschichten:** so viele geschlossene Schichten (Wand + Füllung) bilden oben den Abschluss (0 = offen).
- **Flacher Abschluss oben:** Die Spirale steigt in jeder Runde um eine Schicht an – oben bliebe eine Stufe. Deshalb wird
  die oberste Spiralrunde noch einmal flach auf der Endhöhe abgefahren, mit abnehmendem Fluss (am Anfang voll, am Ende 0):
  Die Oberkante ist eben, und ein Deckel liegt überall gleich dick auf. Das gilt auch für Löcher und für weitere Teile
  (Opferbrücke), die weiter unten enden.
- **Eigene Rippen an der Innenwand:** an = Außen- und Innenrippen treffen sich zwischen den Wänden und verschweißen;
  aus = die Innenwand bekommt keine eigenen Rippen, die Außenrippen reichen bis an die Innenwand.

## STEP-Dateien
`.step`/`.stp` werden automatisch über **Bambu Studio** (muss installiert sein) in Dreiecke umgewandelt.
Die Ausrichtung aus dem CAD bleibt erhalten.

## Grenzen (Vasenmodus)
- Löcher werden über eine Rippe angefahren.
- **Mehrere Löcher nah beieinander** (z. B. Doppelloch): Liegt ein anderes Loch in Rippenreichweite, läuft von der Wand
  des Lochs mit der kleineren Nummer ein **Steg** bis in die Wand des anderen Lochs, oft schräg über den schmalen Bereich
  zwischen ihnen. Erst werden alle Löcher geplant, dann gegeneinander abgeglichen: Eigene Rippen eines Lochs, die einen
  solchen Steg, die Verbindung eines anderen Lochs zur Außenwand oder eine Rippe des anderen Lochs kreuzen würden, werden
  bis zur Berührung gekürzt (verschweißen dort) oder entfallen. Bei zwei freien Rippen gibt immer die des Lochs mit der
  höheren Nummer nach, damit die gekürzte Rippe nicht von Schicht zu Schicht wechselt.
- **Gegenrippen auf der Lochwand:** Liegen zwei Gegenrippen zu eng (zwei Außenrippen dicht nebeneinander, z. B. an
  einer Kreuzung oder an der Kerbe zwischen zwei Löchern), werden sie zu einer in ihrer Mitte zusammengelegt. Sie reicht
  bis zur Spitze der am weitesten hereinragenden Außenrippe (höchstens eine Zugbreite darüber hinaus). Ist die andere
  Außenrippe kürzer, weil sie gerade erst nachwächst, wächst sie bis zur Gegenrippe nach – die Gegenrippe läuft nicht
  mehr seitlich versetzt an der langen Außenrippe entlang.
- **Mehrere getrennte Teile** (z. B. zwei Türme nebeneinander, Einstellung „Mehrere Teile mit Opferbrücke verbinden“):
  Weitere Teile werden über eine **Opferbrücke** (2 Züge, hellorange) in den durchgehenden Pfad eingebunden, bekommen
  eigene Kreuzrippen, Boden und Brim. Die Brücke wächst als dünne Wand vom Bett an mit und wird nach dem Druck
  abgetrennt. Der Spiralstart wird von allen weiteren Teilen weggelegt (auch wenn sie sich erst weiter oben abspalten),
  und die Brücke setzt nie am Spiralstart an. Die Brücke wird **vorausschauend geplant** und ist eine ebene, senkrechte
  Wand: Beim ersten Auftreten eines Teils werden gerade Linien um die kürzeste Verbindung herum durchprobiert (± 24°,
  ± 3 mm quer), und es wird die genommen, die in den folgenden Schichten am längsten passt (beide Züge treffen
  Hauptwand und Teil sauber). Auf dieser Linie bleibt die Brücke Schicht für Schicht – nur die Enden wandern an den
  Wänden mit, die Brücke wird länger oder kürzer. Erst wenn die Linie nicht mehr passt, wird für den Rest neu geplant.
  Kommt der Spiralstart einem Brückenfuß zu nahe, weicht der Start aus (auf der Seite, auf der er bisher lag) – nicht
  die Brücke.
  (Die kürzeste Verbindung geht meist von einer Ecke aus; wandert die Ecke mit der Höhe, drehte sich die Brücke sonst
  Schicht für Schicht wie ein Fächer.) Grenzen: Löcher in weiteren Teilen werden nicht gedruckt, und ein
  niedrigeres Teil bekommt oben keinen Deckel (nur das Hauptteil). Ohne die Einstellung wird wie früher nur das größte
  Teil gedruckt.
- **Höhe von Löchern und weiteren Teilen:** Sie haben eine eigene Rampe, die am Abzweig von der Hauptwand beginnt.
  Springt der Abzweig (andere Verbindungsrippe, Brücke an anderer Stelle, Teil gerade abgespalten), wird der Abstecher so
  verschoben, dass er wieder genau eine Schicht über seiner Wand darunter liegt (keine Lücke/Stufe mehr). In der Schicht,
  in der sich ein Teil abspaltet, gleicht der Fluss den verbleibenden flachen Keil aus.
- Überhänge müssen ohne Stützen druckbar sein.
- Das Teil wird automatisch auf die Bettmitte gesetzt, die Unterseite liegt auf Z = 0.

## Neu bauen
`build.cmd` ausführen (bindet `app.ico` als Programmsymbol ein; das Symbol erzeugt `tools\MakeIcon.cs`). Benötigt nur den C#-Compiler, der in Windows (.NET Framework 4.x) enthalten ist.
Quellcode liegt in `src\`.

## Ideen und Fehler melden
Vorschläge für neue Funktionen und Fehlerberichte gern als [Issue](../../issues/new/choose), auf Deutsch oder Englisch.
Für beides gibt es ein kurzes Formular. Bei Fehlern helfen ein Screenshot, der Inhalt von `SeamlessSlicer.ini` und am
besten das Modell (als .zip). Wer selbst etwas einbauen möchte, kann einen Pull Request schicken.

## Lizenz
MIT – siehe [LICENSE](LICENSE). © 2026 Jumbo
