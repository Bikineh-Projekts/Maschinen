# Änderungen – Gestaltung (Dezember 2026)

Ziel: ein eigenständiges, ruhiges Erscheinungsbild nach Leitwarten-Prinzip (angelehnt an ISA-101).

- **Grundregel:** Normalbetrieb ist grau. Farbe nur bei Abweichung – Rot = Alarm, Gelb = Störung/Abweichung/Aufforderung.
- **Schrift:** IBM Plex Sans (Text), Plex Sans Condensed (Beschriftungen, Navigation, Tabellenköpfe), Plex Mono (Werte, Zeiten, Tags).
- **Formen:** Ecken 2 px, Linien 1 px, keine Schatten, keine Verläufe, keine Icons oder Emojis.
- **Kopfzeile:** heller Balken mit Wortmarke „Maschinendaten · Werk Rostock“, Text-Navigation, Hell/Dunkel als Textknopf.
- **Übersicht:** eine Zeile je Maschine statt Kacheln – Folienbahn als Stationsschema (Pos.-Nr. laut Betriebsanleitung),
  Produktion mit Stundenachse, Soll/Ist-Temperatur mit Toleranzband (±5 K auffällig, ±15 K kritisch), Ereignisprotokoll als Tabelle.
- **Veraltete Daten** (> 30 Min.) werden als solche gekennzeichnet („Seit … keine neuen Daten“) statt wie Live-Werte zu wirken.
- **Status-Logik:** Zustandsmeldungen mit „!“ (z. B. „Bitte Reset-Taste betätigen!“) gelten als Aufforderung (gelb, nicht grün);
  Störungscode „keine“ wird nicht mehr als Störung angezeigt; Temperaturabweichung setzt den Status auf „Temperaturabweichung“.
- **Filter:** ein Datumsfeld je Grenze statt drei Auswahllisten.
- Toleranzen und Grenze für „veraltet“: Konstanten in `MaschinenKachelModelView.cs`.
- **Neue Seite „Energie“** (`/Energie`): geschätzte Heizenergie (kJ) je Tag, Maschine und Programm, Wärme in der Folie,
  kJ je Packung, Ø Soll/Ist-Temperaturen und Abweichungen. Keine Strommessung vorhanden – Annahmen (Heizleistung,
  Folie) stehen in `Models/ModelView/EnergieModelView.cs` (`EnergieAnnahmen`) und auf der Seite unter „Rechenweg“.
- **Temperatur-Zuordnung korrigiert:** Die DB-Spalten `Isstemp1`/`Isstemp2` sind vertauscht befüllt. Spalte `Isstemp2` gehört zu
  `Solltemp1` (Formwerkzeug), `Isstemp1` zu `Solltemp2` (Siegelwerkzeug) – belegt durch Soll/Ist beider Maschinen
  (115/114,3 °C, 140/139,9 °C, 90/100 °C, 180/179,9 °C). Korrigiert zentral in `Models/Data/TemperaturDaten.cs` (Spaltenzuordnung);
  die Datenbank bleibt unverändert.
- Energie-Seite monatlich: Filter „Von Monat – Bis Monat“, eine Zeile je Monat, Maschine und Programm, mit Produktionstagen.
- **Neue Seite „Produktion“** (`/Produktion`): Produktionsläufe je Programm mit Datum, von–bis, Laufzeit, Packungen,
  Packungen/h, Takte/min, geschätzter Heizenergie, kJ je Packung sowie Temperatur-MSE/RMSE; Zusammenfassung je Programm.
- **Übersicht mit Messuhren:** Packungen (gegen Planung bzw. Median der letzten 30 Produktionstage) und beide
  Werkzeugtemperaturen (Soll ± 30 K) als Halbkreis-Uhr mit Zonen grün/gelb/rot und kurzer Erklärung darunter.
- **Produktion und Energie mit Monatsfilter:** Maschine, Programm (separat, nur Programme der gewählten Maschine),
  Monat + Jahr und Zeitraum 1 / 3 / 6 / 12 Monate (bis einschließlich des gewählten Monats). Gemeinsames Partial `_MonatsFilter.cshtml`.
- Produktion: Spalten MSE Form, MSE Siegel, RMSE und Abweichung Form/Siegel aus den Tabellen entfernt (Temperatur wird kaum erfasst).
- **Produktion: Vorschlag Programmreihenfolge** je Maschine – Programme nach Siegel-Solltemperatur als Glockenkurve
  (kühl → heiß → kühl), Normalverteilung μ ± σ, Plan mit Uhrzeiten und Vergleich der Temperatursprünge Ist/Vorschlag.
  Solltemperaturen: gemessen aus Temperaturdaten, sonst Annahmen in `Helper/ProgrammTemperaturen.cs` (bitte ersetzen).
- Leistungstabelle ohne „Tagesz.“ und „Anteil Takte“.
- Tabellenkopf in Stahlblau mit weißer Schrift, aktiver Reiter in derselben Farbe.
- Tabellen: ruhige Zebra-Streifen, Werte zentriert unter der Spaltenüberschrift, keine Balken in Tabellen.

# Änderungen – Optimierung DbContext & Datenzugriff

Namen von Klassen, Tabellen, Controllern und Views sind unverändert. .NET 8 / EF Core 8 / **nur PostgreSQL**.

## Datenbank & DbContext
- Ausschließlich PostgreSQL (Npgsql). SQL Server, LocalDB und das SQL-Server-Projekt sind entfernt.
- Connection String als `Host=…;Database=…` oder als Render-URL `postgres://…` (wird automatisch umgewandelt).
- `MaschinenDbContext`: doppelte Konfiguration entfernt, Maschinen-Beziehungen über eine gemeinsame
  Methode, alle Datumsfelder zentral als `timestamp without time zone` (auch MHD).
- `Leistungsdaten`: `[Table("leistungsdaten")]` widersprach dem DbContext → vereinheitlicht.
- `Alarmdaten`: AM1–AM94 als `bool?` (NULL-Werte lösen keine Exception mehr aus).
- Startprüfung: Beim Start steht im Log, ob PostgreSQL erreichbar ist – bzw. die genaue Ursache.

## Leistung
- Leistung, Abzug, Temperatur, Alarm: Seitenaufteilung in der Datenbank (nur 50 Datensätze pro Seite).
- Alarm & Häufigkeit: Filter „Alarm aktiv“ in SQL, kein Reflection mehr.
- Zustand & Störung: Maschinenfilter in der Datenbank statt im Speicher.
- Startseite lädt nur noch die letzten 20 Planungen.
- Alle Leseabfragen ohne Change-Tracking (`AsNoTracking`).

## Fehler behoben
- `_ViewImports.cshtml`/`_ViewStart.cshtml` lagen in `Views/Shared` und galten nur dort
  → `asp-action`-Formulare (z. B. Planung speichern) funktionierten in anderen Views nicht.
- Filter „bis“ ergab einen Tag zu viel.
- Planung: Es wurde nur die erste Produktionszeile gespeichert – jetzt alle Zeilen plus Störungen.
- Drei Dateien waren ISO-8859-kodiert (Umlaute kaputt) → UTF-8.

## Datenbank-Skripte (Ordner `Datenbank/PostgreSQL`)
| Datei | Zweck |
|---|---|
| `00_Schema.sql` | Alle Tabellen (nur fehlende werden angelegt) + Beispiel-Maschinen 1, 2, 4 |
| `01_PlanungStoerungen.sql` | Neue Tabelle für Störungen aus der Planung – **auch auf Render einmal ausführen** |
| `02_Indizes.sql` | Indizes für schnelle Zeitraum-Abfragen |

## Lokal starten
1. PostgreSQL für Windows installieren (inkl. pgAdmin), Passwort für `postgres` merken.
2. Datenbank einrichten (fragt nach dem Passwort):
   `powershell -ExecutionPolicy Bypass -File .\Datenbank\Postgres_lokal_einrichten.ps1`
   Mit echter Sicherung: zusätzlich `-Backup C:\Pfad\Maschinen.backup`
3. In `Maschin/appsettings.Development.json` bei `Password=` dein Passwort eintragen.
4. Starten: `dotnet run --project .\Maschin\MaschinenDataein.csproj --launch-profile https`

Gegen die Render-Datenbank arbeiten: statt Schritt 2–3 den externen Connection String aus dem
Render-Dashboard per User Secrets setzen (Rechtsklick Projekt → „Geheime Benutzerschlüssel verwalten“):
```json
{ "ConnectionStrings": { "DefaultConnection": "postgres://benutzer:passwort@host.frankfurt-postgres.render.com/datenbank" } }
```

## Oberfläche (Update 2)
- **Seitennavigation wie bei Google:** ‹ Zurück · 1 … 4 5 **6** 7 8 … 42 · Weiter ›, dazu
  „Einträge 51–100 von 1.234“ und ab 10 Seiten ein Feld „Seite [ ] Los“. Blättern auch mit ← / →.
- Alarm-Seite zeigt jetzt ebenfalls die Seitennavigation (vorher nur die ersten 50 Einträge).
- Navigationsleiste mit Symbolen, aktuelle Seite hervorgehoben, auf dem Handy einklappbar.
- Filter als Karte, Tabellen im einheitlichen Kartenlook, Zahlen rechtsbündig mit Tausenderpunkt.
- Klare Hinweise: „Zeitraum wählen und filtern“ bzw. „Keine Daten im gewählten Zeitraum“.
- Ladebalken beim Seitenwechsel, „Nach oben“-Knopf, Druckansicht ohne Navigation und Filter.
- Aktive Alarme als farbige Markierungen; Startseite ohne Reflection.

## Render wach halten (Update 3)
- `/health`: antwortet sofort mit „OK“ (ohne Datenbank). `/health?db=1` prüft zusätzlich die Datenbank.
- `WachHalteDienst`: Die App pingt sich auf Render alle 10 Minuten selbst (über `RENDER_EXTERNAL_URL`).
- GitHub-Workflow pingt `https://maschinen.onrender.com/health` alle 5 Minuten von außen
  (vorher wurde dort eine andere App, `market-pipeline`, angepingt). Weitere Adressen über die
  Repository-Variable `PING_URLS`.
- Dockerfile mit ReadyToRun: schnellerer Start nach Neustarts und Deploys.
- Hinweis: Render gibt 750 freie Stunden pro Monat und Workspace. Ein dauerhaft wacher Dienst
  braucht ~744 – zwei dauerhaft wache kostenlose Dienste im selben Workspace gehen sich nicht aus.

## Smartphone-Ansicht (Update 4)
- Unter 768 px werden alle Tabellen automatisch zu Karten („Bezeichnung … Wert“); die
  Bezeichnungen setzt `site.js` aus dem Tabellenkopf – auch für später hinzugefügte Zeilen.
  Eine Tabelle mit Klasse `tabelle-quer` bleibt eine normale Tabelle.
- Planung: Eingabezeilen als zweispaltige Karten, Artikel und Störungsgrund über volle Breite.
- Seitennavigation passt auf 360-px-Bildschirme in eine Zeile, größere Tippflächen.
- Filter-Knöpfe nebeneinander in voller Breite, Eingabefelder mit 16 px (kein Auto-Zoom auf dem iPhone).
- Diagramm-Seiten mit kleineren Abständen, Kennzahlen zweispaltig, Leistungs-Raster bricht um.
- Häufige Meldungen: Überschrift war fast weiß auf hellem Hintergrund.
- PC: breite Tabellen verbreitern die Seite nicht mehr.

## Farbsystem „Leitstand“ mit Hell/Dunkel (Update 5)
- Einheitliche Farben für alle Seiten als CSS-Variablen in `site.css`: Petrol als Akzent,
  kühle Stahlgrau-Flächen, Schrift IBM Plex Sans. Alle Textfarben erfüllen WCAG-Kontrast (≥ 4,5:1).
- Dunkler Modus: folgt automatisch dem Gerät, Umschalter (Mond/Sonne) in der Navigation,
  Auswahl wird im Browser gemerkt. Eigene, für dunkle Flächen abgestimmte Farbstufen.
- Statusfarben nur für Zustände (gut / Warnung / ernst / kritisch), immer mit Symbol oder Text:
  Alarme als rote Markierungen mit Symbol, Leistungsbalken grün/gelb/rot.
- Diagramme (Leistung, Temperatur, Häufigkeit): kein fester Dunkel-Look mehr, Farben kommen aus dem
  Farbsystem und passen zu Hell und Dunkel. Serienfarben in fester Reihenfolge, geprüft auf
  Farbenblindheit (beide Modi bestanden); ab der 9. Serie neutral grau statt Farbwiederholung.
- Produktionsplanung ohne eigene bunte Verläufe, nutzt dieselben Farben.
- Tabellenköpfe ruhig hellgrau statt schwarz, keine Schreibmaschinenschrift und keine
  Großbuchstaben-Beschriftungen mehr.

## Startseite mit Maschinen-Kacheln und Hausfarben (Update 6)
- Startseite neu: pro Maschine eine Kachel mit Zustand (Farbe + Symbol + Text), Programm,
  Packungen und Takten des Produktionstags, Fortschritt gegenüber der Soll-Menge aus der Planung,
  Takte je Stunde als Verlauf, Temperaturen Ist/Soll, aktive Alarme bzw. letzte Störung und
  „Stand vor …“ (zeigt sofort, ob Daten aktuell sind).
- Lageanzeige oben: Anzahl Maschinen mit Alarm, mit Störung und ohne Meldung.
- „Letzte Ereignisse“: Alarme, Störungen und Zustandswechsel aller Maschinen in einer Zeitleiste
  statt drei getrennter Tabellen.
- Hausfarben: maritimes Blau als Hauptfarbe, Rot als schmaler Markenstreifen unter der Navigation.
  Ändern in `site.css` über `--md-akzent…` und `--md-marke-rot`.

## Analyse-Reiter auf allen Datenseiten (Update 7)
- Abzug, Alarm, Zustand, Störung: Reiter „Analyse | Tabelle“. Die Analyse zeigt für den
  gefilterten Zeitraum Kennzahlen und Diagramme (Berechnung in `Helper/AnalyseHelper.cs`):
  - Abzug: Abzuglänge im Verlauf je Maschine, Ø Packungen pro Abzug je Programm, Datensätze je Maschine
  - Alarm: häufigste Alarme (Top 10), Alarme im Verlauf, Alarme je Maschine
  - Störung: häufigste Störungen, Störungen im Verlauf, Störungen je Maschine
  - Zustand: Zeit je Zustand und Maschine (gestapelt), Dauer je Zustand, häufigste Zustände
    (ein Zustand gilt bis zum nächsten Wechsel; Lücken über 4 Std. werden nicht gezählt)
- Zeitachse automatisch: bis 2 Tage je Stunde, sonst je Tag.
- Zustand und Störung: Tabelle jetzt mit Seitennavigation (vorher wurde alles auf einmal geladen).
- Leistung und Temperatur: gleiche Reiterleiste; Diagramme laden beim Öffnen des Reiters.
- Der zuletzt gewählte Reiter wird je Seite gemerkt; beim Blättern öffnet sich die Tabelle.
- Chart.js wird einmal zentral im Layout geladen.

## Update 8 – Grafana als Vorlage, Code bleibt in ASP.NET
- Kein separates Grafana-Import-Dashboard: Die Grafana-Website dient nur als Designreferenz. Diagramme und Kennzahlen bleiben in Chart.js innerhalb der vorhandenen MVC-Anwendung.
- Startseite, Filter, Planung und Analyse begrenzen die Oberfläche auf die zwei zuletzt aktiven Maschinen; leere Demo-Stammdatensätze ohne Messdaten erscheinen nicht als dritte Maschine.
- Temperaturverläufe unterscheiden beide Maschinen bei gemeinsamer Auswahl in separaten Serien. Soll- und Istlinien sind durch Strichmuster und Beschriftung unterscheidbar.
- Leistungsanalyse berechnet Differenzen aus Zählerständen statt Zähler-Snapshots zu summieren. Zähler-Resets werden erkannt; bei leeren Zeiträumen wird kein fremder Zeitraum als Ersatz angezeigt.
- Produktionszeitreihe zeigt Takte und Packungen getrennt je Maschine und verwendet getrennte Achsen für die beiden Einheiten.
- Relative Paketzahl wird nicht mehr als echte Anlagenleistung/OEE bezeichnet, da Soll-Takt- und Laufzeitdaten fehlen.
- Leistungs- und Temperaturdiagramme wurden für schmale Smartphone-Ansichten verbessert.

## Update 9 – Temperaturregel
- Nur `Isstemp2` wird immer durch 10 geteilt (alle Maschinen, 1000 → 100,0 °C).
  `Solltemp1`, `Isstemp1` und `Solltemp2` bleiben unverändert. Die frühere Ausnahme für Maschine 4 ist entfernt.
- Regel zentral in `Helper/SiteHelper.cs` (`Isstemp2Teiler = 10`); genutzt von Startseite,
  Temperatur-Tabelle und Temperatur-Analyse (Diagramme, Abweichung, Bias, RMSE).

## Update 10 – Fehler in den Zeitverläufen behoben
- Leistung und Temperatur: Bei mehr als 500 Messpunkten wurde über die gemeinsame Liste beider
  Maschinen ausgedünnt („jeder n-te Punkt“). Da die Punkte abwechselnd liegen, konnte eine Maschine
  komplett verschwinden. Jetzt wird je Maschine getrennt ausgedünnt.
- Zeitverläufe ohne Einblend-Animation: wurde sie durch eine Größenänderung (Reiterwechsel,
  Drehen des Handys) unterbrochen, blieb die Linie nur teilweise gezeichnet.

## Update 11 – Realistische Temperaturen
- Jeder Temperaturwert wird so lange durch 10 geteilt, bis er unter 1000 °C liegt
  (1000 → 100,0 °C, 10000 → 100,0 °C, 20000 → 200,0 °C). Isstemp2 wird vorher wie bisher ÷ 10 geteilt.
- Gilt überall: Startseite, Temperatur-Tabelle, Diagramme, Abweichung, Bias und RMSE (alles über SiteHelper).
- Obergrenze auf 250 °C gesenkt (Form-/Siegeltemperaturen ca. 20–200 °C): 900 → 90,0 °C, 450 → 45,0 °C.

## Update 12 – Messdaten der Masterarbeit, Regelgüte, Regression
- **Import** (`Helper/TemperaturImport.cs`, einmalig beim Start): `Daten/Temperaturdaten_10s.csv.gz`
  (Temperaturdaten.csv, 22.11.2024 – 08.05.2025, auf einen Wert je 10 s und Maschine ausgedünnt, 479.396 Zeilen)
  wird per COPY in „Temperaturdaten“ geschrieben – nur wenn die Tabelle weniger als 100.000 Zeilen hat und
  nur außerhalb bereits vorhandener Zeiträume je Maschine. Das Log nennt die Anzahl und die höchste Id davor
  (Rückgängig: `DELETE FROM "Temperaturdaten" WHERE "Id" > <Id aus dem Log>;`).
- In der CSV wechselt die Belegung der Ist-Spalten (M2 ab 24.03.2025, M1 im April). Beim Ausdünnen wurde
  je Maschine und Tag geprüft, welche Ist-Spalte zu Solltemp1 passt, und auf die Konvention der Datenbank
  gebracht (Spalte Isstemp2 = Formwerkzeug).
- **Gültige Werte** (`SiteHelper.IstGueltig/SollGueltig`): Ist 20–260 °C, Soll 50–260 °C. 10000 (Fühler liefert nicht)
  und Soll-Sprünge beim Programmwechsel werden nicht mehr als Temperatur angezeigt oder gerechnet
  (Startseite, Energie, Produktion, Temperatur-Tabelle zeigt „–“).
- **Temperatur → Regelgüte**: je Maschine und Werkzeug Histogramm der Abweichung Ist − Soll (2-K-Klassen) mit
  angepasster Normalverteilung, μ, σ, Anteil in ±5 K und Cpk = min(10 − μ, μ + 10) / 3σ
  (Toleranz ±10 K aus der Masterarbeit). Je Programm als Tabelle. Aggregation in der Datenbank.
- **Produktion → Regression** je Programm: Packungen = a + b · Laufzeit (kleinste Quadrate über alle Läufe,
  ab 3 Läufen). b = Leistung, a = Anlaufverlust (≈ −a/b Minuten), R². Ersetzt die Balken „Leistung je Programm“;
  die MSE-Balken entfallen (Regelgüte jetzt auf der Temperaturseite).
- **Vorschlag Reihenfolge** vereinfacht: eine Kennzahl (Temperatursprünge vorher → nachher), Balken + Gauß-Kurve
  aus Kleinste-Quadrate-Anpassung mit R²; Liste einklappbar. Solltemperaturen je Programm jetzt aus den
  Messdaten (Median); nur KOCHSCHINK und 6.2 GAS HF bleiben Annahme.

## Update 13 – Verständlich für Nicht-Fachleute
- Neuer Block **„Das Wichtigste“** (`Views/Shared/_Fazit.cshtml`, `Erkenntnis`) oben auf Temperatur, Energie und Produktion:
  Ampel, eine große Zahl, ein Satz in Alltagssprache, darunter „Was tun?“. Die Sätze werden aus denselben Berechnungen
  erzeugt (Regelgüte, Regression, Reihenfolge-Vorschlag, Energieschätzung).
- Temperatur: je Werkzeug „x % der Zeit im Ziel“ mit Balken zu kalt | im Ziel | zu warm. Histogramm, Normalverteilung
  und Cpk sowie die Messwerttabelle sind eingeklappt („für Fachleute“).
- Produktion: Regression als Sätze („≈ 1.200 Packungen pro Stunde · Anlauf kostet ≈ 12 min · Verlässlichkeit hoch“),
  Vorschlag als Kette Uhrzeit → Programm → Temperatur. Tabellen eingeklappt.
- Energie: kWh statt kJ, Euro-Schätzung (Annahme 0,25 €/kWh in `EnergieAnnahmen.StrompreisEuroKwh`), kWh je 1.000 Packungen.
  Abweichungsdiagramm entfernt (steht auf der Temperaturseite), Tabellen und Rechenweg eingeklappt.

## Update 14 – Energie: Wo geht Energie verloren?
- Neuer Abschnitt auf der Seite Energie (`Views/Energie/_Verluste.cshtml`, Modell `Energieverlust`), berechnet im gewählten Zeitraum:
  - **Heißer Stillstand**: Lücken über 10 min zwischen zwei Takten am selben Tag (bis 4 h). Anteil an der Heizzeit, kWh, €,
    Ersparnis durch Standby (nach 15 min, 50 K tiefer, 10 min Wiederaufheizen abgezogen) und Hochrechnung aufs Jahr (220 Tage je Maschine).
  - **Wann**: Wochentag × Uhrzeit als Farbraster; **wie lange**: Häufigkeit nach Dauer.
  - **Programmwechsel**: Minuten vom letzten Takt des alten bis zum ersten Takt des neuen Programms (Median, Summe).
  - **Umstellen der Temperatur**: Siegelwerkzeug, neuer Sollwert ≥ 5 K → Minuten bis Ist ±5 °C; Aufheizen vs. Abkühlen,
    Anteil der Abkühlungen, die den Sollwert nicht erreichen.
- Annahmen in `EnergieAnnahmen` (Standby, Hochrechnung, Strompreis).

## Update 15 – Vereinfachung für die Präsentation
- **Produktion**: Kennzahlen Packungen, je Tag, Laufzeit, Tempo; Diagramme „Was wurde wann produziert?“, „Wie viel je Programm?“,
  „Wie schnell je Programm?“. Regression, Energie-Spalten und MSE-Erklärung entfernt. Vorschlag nur noch mit μ und σ.
- **Energie**: „Energie je Programm“ – kWh und € je Programm, kWh je 1.000 Packungen, Verlauf je Monat. Weg B (Folie),
  Temperaturspalten und Abweichungen entfernt. „Wo geht Energie verloren?“ nur noch heißer Stillstand (+ Mittagspause) mit einem Balkendiagramm.
- **Temperatur**: Histogramm, Normalverteilung und Cpk entfernt; je Programm nur „im Ziel“, Mittelwert und Schwankung (σ).
- Der Code der entfernten Auswertungen liegt in der Git-Historie (Update 12–14).

## Update 16 – Lange Zeiträume
- Temperatur: Regelgüte nur im laufenden Betrieb – die ersten 15 min nach Start (Lücke > 10 min) oder neuem Sollwert (≥ 5 K)
  zählen nicht (Kriterium der Masterarbeit). Berechnung jetzt zeilenweise in C# statt per SQL-Gruppierung.
- Produktion: „Was wurde wann produziert?“ fasst automatisch zusammen – bis 6 Wochen je Tag, bis 6 Monate je Woche, sonst je Monat.
- Energie: „Heizzeit“ über 6 Monate nur noch je Maschine.
- Vorschlag: wieder die angepasste Linie (wie vor Update 15), ohne μ/σ-Markierung.
