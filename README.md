# Maschinendaten – Verpackungsmaschinen auswerten

🌐 **Sprache:** Deutsch | [English](README.en.md)

Webanwendung zur Maschinendatenerfassung und -auswertung für **VARIOVAC**-Verpackungsmaschinen mit **Siemens-S7**-Steuerung.
Entstanden aus der Masterarbeit *„Analysetechniken zur Steigerung der Betriebseffizienz von Verpackungsmaschinen“*
(Universität Rostock, in Zusammenarbeit mit der Rostocker Wurst- und Schinkenspezialitäten GmbH).

**Live-Demo:** https://maschinen.onrender.com (Daten aus dem Zeitraum der Masterarbeit, Nov. 2024 – Mai 2025)

## Datenfluss

```
S7-Steuerung ──OPC DA/UA──► Softing dataFEED ──► PostgreSQL ──► ASP.NET Core MVC (diese Anwendung)
```

Die OPC-Anbindung schreibt die Messdaten mit einer **MaschinenId** in die Tabellen der Datenbank.
Die Anwendung liest sie, rechnet Kennzahlen und zeigt sie an.

## Seiten

| Seite | Inhalt |
|---|---|
| **Übersicht** | Je Maschine: Status, Temperaturen (Messuhren), Packungen heute, letzte Ereignisse |
| **Produktion** | Was wurde wann und wie viel produziert – je Programm, Tempo (Packungen/Stunde), Vorschlag für die Programmreihenfolge |
| **Energie** | Geschätzter Heizstrom je Programm (kWh, €), je 1.000 Packungen, heißer Stillstand („Wo geht Energie verloren?“) |
| **Temperatur** | Anteil der Zeit im Zielbereich (±5 °C), zu kalt / zu warm, Mittelwert und Schwankung je Werkzeug und Programm |
| Leistung, Abzug, Zustände, Störungen, Alarme | Rohdaten als Tabellen mit Filter; Zustände, Störungen und Alarme mit Auswertung |
| Häufigkeit, Planung | Häufigste Meldungen; Produktionsplanung je Tag |
| **Einstellungen** (Zahnrad) | Maschinen und Programme verwalten |

Oben auf Produktion, Energie und Temperatur steht **„Das Wichtigste“**: die Ergebnisse in Alltagssprache mit Ampel und einem Vorschlag, was zu tun ist.

## Eine neue Maschine hinzufügen

1. In der OPC-Anbindung die neue Steuerung (IP-Adresse) verbinden und ihre Daten mit einer neuen `MaschinenId` in dieselbe Datenbank schreiben.
2. In der Anwendung unter **Einstellungen** eine Maschine mit genau dieser Id anlegen (Bezeichnung, IP-Adresse, „Aktiv“).
3. Die Programmnummern der Steuerung mit Namen eintragen.

Die Maschine erscheint danach auf allen Seiten und in allen Filtern. Am Code muss nichts geändert werden.
Zum Bearbeiten wird ein Passwort gebraucht (siehe Konfiguration); ohne Passwort ist die Seite nur lesbar.

## Eine andere Datenbank verwenden

Nur den Connection String ändern. Beim Start legt die Anwendung fehlende Tabellen, Indizes und Beispiel-Stammdaten selbst an
([`Maschin/Datenbank/Schema.sql`](Maschin/Datenbank/Schema.sql)); vorhandene Daten bleiben unverändert.

## Konfiguration

In `appsettings.json` oder als Umgebungsvariable (`:` wird zu `__`, z. B. `Verwaltung__Passwort`):

| Schlüssel | Bedeutung |
|---|---|
| `ConnectionStrings:DefaultConnection` | PostgreSQL, z. B. `Host=localhost;Database=Maschinendaten;Username=postgres;Password=…` – auch `DATABASE_URL` im URL-Format (Render) |
| `Verwaltung:Passwort` | Passwort zum Bearbeiten unter „Einstellungen“ |
| `Anlage:Name` | Untertitel im Kopf, z. B. „Werk Rostock · VARIOVAC“ |
| `Masterarbeit:TemperaturImport` | `true`: Temperaturdaten der Masterarbeit einmalig in eine leere Datenbank laden (nur Maschinen 1 und 2) |

Annahmen der Energieschätzung (Heizleistung, Strompreis, Standby) stehen in
[`EnergieAnnahmen`](Maschin/Models/ModelView/EnergieModelView.cs) – es gibt keinen Stromzähler an den Maschinen.

## Lokal starten

Voraussetzungen: .NET 8 SDK und PostgreSQL.

```bash
createdb Maschinendaten
cd Maschin
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Database=Maschinendaten;Username=postgres;Password=…"
dotnet user-secrets set "Verwaltung:Passwort" "…"
dotnet run
```

Unter Windows richtet `Datenbank/Postgres_lokal_einrichten.ps1` die Datenbank ein (optional mit einer `pg_dump`-Sicherung).

## Projektstruktur

```
Maschin/
├── Controllers/        Seiten (je Bereich ein Controller), Controllers/Model: gemeinsame Basis und Filter
├── Models/Data/        Tabellen der Datenbank (Entity Framework Core)
├── Models/ModelView/   Daten für die Seiten, inkl. Berechnungen (Energie, Produktion, Regelgüte)
├── Helper/             Schema, Programmnamen, Temperatur-Umrechnung, Filter, Auswertungen, Import
├── Views/              Razor-Seiten; Shared: Layout, Filter, Tabellen, „Das Wichtigste“
├── Datenbank/Schema.sql  Datenbankschema (wird beim Start ausgeführt)
├── Daten/              Temperaturdaten der Masterarbeit (für den einmaligen Import)
└── wwwroot/            CSS, JavaScript
.github/workflows/      build.yml: Build und Seitentest bei jedem Push · ping-render.yml: Render wach halten
Dockerfile              Deployment (Render)
```

## Technik

ASP.NET Core 8 MVC · Entity Framework Core 8 mit Npgsql · PostgreSQL · Chart.js · Bootstrap 5 · Docker / Render.

Jeder Push wird auf GitHub gebaut und getestet: Die Anwendung startet mit einer leeren Datenbank, lädt Testdaten
und ruft alle Seiten auf Desktop- und Handybreite auf ([`.github/workflows/build.yml`](.github/workflows/build.yml)).

## Hinweise zu den Daten

- Temperaturen liefert die Steuerung in 1/10 °C. Der Wert 10000 bedeutet „Fühler liefert nicht“ und wird ignoriert.
- Packungen und Takte sind Zählerstände; Mengen sind die Differenzen (Zähler-Reset wird erkannt).
- Bewertet wird die Temperatur nur im laufenden Betrieb: die ersten 15 Minuten nach Start oder Programmwechsel zählen nicht.

---

Masterarbeit M. Bikineh, Universität Rostock (IEF), Studiengang Master ITTI.
