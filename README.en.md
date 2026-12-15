# Machine Data – analysing packaging machines

🌐 **Language:** [Deutsch](README.md) | English

Web application for collecting and analysing machine data from **VARIOVAC** packaging machines with **Siemens S7** controllers.
Built for the master's thesis *"Analysis techniques for increasing the operating efficiency of packaging machines"*
(University of Rostock, in cooperation with Rostocker Wurst- und Schinkenspezialitäten GmbH).

**Live demo:** https://maschinen.onrender.com (data from the thesis period, Nov 2024 – May 2025)

## Data flow

```
S7 PLC ──OPC DA/UA──► Softing dataFEED ──► PostgreSQL ──► ASP.NET Core MVC (this application)
```

The OPC connector writes measurements with a **machine id** into the database tables; the application reads them,
computes key figures and displays them. The user interface is in German.

## Main pages

- **Übersicht** (overview): status, temperatures and today's packages per machine
- **Produktion**: what was produced when, packages per program and per hour, suggested program order
- **Energie**: estimated heating electricity per program (kWh, €), per 1,000 packages, energy lost while standing hot
- **Temperatur**: share of time within ±5 °C of the set point, mean and spread per tool and program
- **Einstellungen** (gear icon): manage machines (id, name, IP address, active) and program names

Each analysis page starts with **"Das Wichtigste"** – the results in plain language with a traffic light and a suggested action.

## Adding a machine

1. Connect the new PLC in the OPC connector and write its data with a new machine id into the same database.
2. In **Einstellungen**, create a machine with exactly that id and set it active.
3. Enter the PLC's program numbers and names. No code changes are needed.

## Configuration

`appsettings.json` or environment variables (`Verwaltung__Passwort` etc.):
`ConnectionStrings:DefaultConnection` (PostgreSQL), `Verwaltung:Passwort` (password for editing settings),
`Anlage:Name` (subtitle), `Masterarbeit:TemperaturImport` (load the thesis temperature data into an empty database).

On start-up the application creates missing tables itself ([`Maschin/Datenbank/Schema.sql`](Maschin/Datenbank/Schema.sql)),
so a new, empty PostgreSQL database is enough.

## Run locally

```bash
createdb Maschinendaten
cd Maschin
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Database=Maschinendaten;Username=postgres;Password=…"
dotnet run
```

## Stack

ASP.NET Core 8 MVC · EF Core 8 (Npgsql) · PostgreSQL · Chart.js · Bootstrap 5 · Docker / Render.
Every push is built and tested on GitHub Actions (application started against an empty database, all pages checked on desktop and mobile width).
