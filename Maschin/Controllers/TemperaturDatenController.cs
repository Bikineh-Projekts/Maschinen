using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using MaschinenDataein.Controllers.Model;
using MaschinenDataein.Helper;
using MaschinenDataein.Models;
using MaschinenDataein.Models.ModelView;
using MaschinenDataein.Models.PaginatedModel;
using X.PagedList;


namespace MaschinenDataein.Controllers
{
    public class TemperaturDatenController : ControllerModel
    {
        public TemperaturDatenController(MaschinenDbContext context)
            : base(context, "TemperaturDaten")
        {
        }

        public IActionResult Index()
        {
            _actionName = "Data";
            FilterModelView model = GetFilterModelViewCookie();
            SetViewBagFilter(model, "Data", "TemperaturDaten");
            ViewData["IsShowId"] = true;
            return View();
        }

        public IActionResult Data(int pageNumber)
        {
            _actionName = "Data";
            FilterModelView model = GetFilterModelViewCookie();
            SetViewBagFilter(model, "Index", "TemperaturDaten");

            var aktiveMaschinenIds = DropDownListHelper.GetAktiveMaschinen(_context).Select(m => m.Id).ToList();

            var query = _context.Temperaturdaten
                .Include(x => x.Maschine)
                .ImZeitraum(model.DatumVon, model.DatumBis)
                .FuerAktiveMaschinen(model.MaschinenId, aktiveMaschinenIds)
                .NeuesteZuerst();

            if (pageNumber <= 0)
                pageNumber = 1;

            // Nur die aktuelle Seite aus der Datenbank laden
            var pagedList = query.ToPagedList(pageNumber, 50);

            List<TemperaturdatenModelView> modelView = pagedList
                .Select(x => new TemperaturdatenModelView
                {
                    Id          = x.Id,
                    MaschinenId = x.MaschinenId,
                    Maschine    = x.Maschine?.Bezeichnung,
                    Timestamp   = x.Timestamp,
                    Name        = ProgrammnamenHelper.GetName(x.MaschinenId, x.PRnummer),
                    Solltemp1   = x.Solltemp1,
                    Isstemp1    = x.Isstemp1,
                    Solltemp2   = x.Solltemp2,
                    Isstemp2    = x.Isstemp2
                })
                .ToList();

            PaginatedListItem paginatedListItem = new(
                pagedList.PageNumber,
                pagedList.PageCount,
                pagedList.IsFirstPage,
                pagedList.IsLastPage,
                "Data"
            )
            {
                TotalItemCount  = pagedList.TotalItemCount,
                FirstItemOnPage = pagedList.FirstItemOnPage,
                LastItemOnPage  = pagedList.LastItemOnPage
            };

            ViewData["PaginatedListItem"] = paginatedListItem;
            ViewData["IsShowId"]          = true;
            var guete = BerechneRegelguete(model, aktiveMaschinenIds);
            ViewBag.Regelguete = guete;
            ViewBag.Fazit = Erkenntnisse(guete);

            return View("Index", modelView);
        }

        /// <summary>
        /// Übersetzt die Regelgüte in Aussagen für Nicht-Fachleute: je Maschine und Werkzeug
        /// „hält gut“ / „zu kalt“ / „schwankt“, mit dem Programm, bei dem es am schlechtesten läuft, und einem nächsten Schritt.
        /// </summary>
        private static List<Erkenntnis> Erkenntnisse(List<RegelgueteMaschine> guete)
        {
            var de = CultureInfo.GetCultureInfo("de-DE");
            var liste = new List<Erkenntnis>();
            foreach (var m in guete)
            {
                foreach (var (werkzeug, g, waehle) in new (string, Regelguete, Func<(string Programm, Regelguete Form, Regelguete Siegel), Regelguete>)[]
                         { ("Formwerkzeug", m.Form, p => p.Form), ("Siegelwerkzeug", m.Siegel, p => p.Siegel) })
                {
                    if (g.N == 0) continue;
                    var richtung = g.Mu < -0.5 ? $"im Schnitt {Math.Abs(g.Mu).ToString("0", de)} °C unter dem Sollwert"
                                 : g.Mu > 0.5 ? $"im Schnitt {g.Mu.ToString("0", de)} °C über dem Sollwert"
                                 : "im Schnitt genau auf dem Sollwert";
                    var schlechtestes = m.Programme.Where(p => waehle(p).N >= 100)
                        .OrderBy(p => waehle(p).AnteilInToleranz5).FirstOrDefault();
                    var e = new Erkenntnis
                    {
                        Stufe = g.Ampel,
                        Zahl = g.AnteilInToleranz5.ToString("0", de) + " %",
                        ZahlText = "der Zeit im Ziel",
                        Titel = $"{m.Maschine} · {werkzeug} {g.Urteil}",
                        Text = $"Die Temperatur liegt {richtung}. Zu kalt: {g.AnteilKalt.ToString("0", de)} % der Zeit, zu warm: {g.AnteilWarm.ToString("0", de)} %."
                    };
                    if (g.Ampel != ErkenntnisStufe.Gut)
                    {
                        var wo = schlechtestes.Programm != null && waehle(schlechtestes).AnteilInToleranz5 < g.AnteilInToleranz5 + 0.5
                            ? $" Am deutlichsten beim Programm {schlechtestes.Programm} (nur {waehle(schlechtestes).AnteilInToleranz5.ToString("0", de)} % im Ziel)."
                            : "";
                        e.Tun = (g.AnteilKalt > g.AnteilWarm
                                    ? $"Heizung und Temperaturfühler des {werkzeug}s prüfen – das Werkzeug erreicht den Sollwert oft nicht."
                                    : $"Regelung des {werkzeug}s prüfen lassen – es wird oft zu warm, das kostet Energie und kann die Siegelnaht schädigen.")
                                + wo;
                    }
                    liste.Add(e);
                }
            }
            return liste.OrderByDescending(e => e.Stufe).ToList();
        }

        /// <summary>
        /// Regelgüte je Maschine und Werkzeug im Filterzeitraum – vollständig in der Datenbank aggregiert
        /// (Summen, Quadratsummen, 2-K-Klassen), damit auch Millionen Messwerte schnell bleiben.
        /// Nur gültige Rohwerte (siehe SiteHelper.IstGueltig/SollGueltig); alle Rohwerte in 1/10 °C.
        /// </summary>
        private List<RegelgueteMaschine> BerechneRegelguete(FilterModelView filter, List<long> aktiveIds)
        {
            var namen = DropDownListHelper.GetAktiveMaschinen(_context).ToDictionary(m => m.Id, m => m.Bezeichnung);
            var basis = _context.Temperaturdaten.AsNoTracking()
                .ImZeitraum(filter.DatumVon, filter.DatumBis)
                .FuerAktiveMaschinen(filter.MaschinenId, aktiveIds)
                .Where(x => x.Isstemp1 >= SiteHelper.IstMin && x.Isstemp1 <= SiteHelper.IstMax
                         && x.Isstemp2 >= SiteHelper.IstMin && x.Isstemp2 <= SiteHelper.IstMax
                         && x.Solltemp1 >= SiteHelper.SollMin && x.Solltemp1 <= SiteHelper.SollMax
                         && x.Solltemp2 >= SiteHelper.SollMin && x.Solltemp2 <= SiteHelper.SollMax);

            // Kennzahlen je Maschine und Programm (Form = Werkzeug 1, Siegel = Werkzeug 2)
            var summen = basis
                .GroupBy(x => new { x.MaschinenId, x.PRnummer })
                .Select(g => new
                {
                    g.Key.MaschinenId,
                    g.Key.PRnummer,
                    N = g.LongCount(),
                    S1 = g.Sum(x => (x.Isstemp1 - x.Solltemp1) / 10.0),
                    Q1 = g.Sum(x => (x.Isstemp1 - x.Solltemp1) / 10.0 * ((x.Isstemp1 - x.Solltemp1) / 10.0)),
                    T1 = g.LongCount(x => x.Isstemp1 - x.Solltemp1 <= 50 && x.Solltemp1 - x.Isstemp1 <= 50),
                    K1 = g.LongCount(x => x.Solltemp1 - x.Isstemp1 > 50),
                    W1 = g.LongCount(x => x.Isstemp1 - x.Solltemp1 > 50),
                    S2 = g.Sum(x => (x.Isstemp2 - x.Solltemp2) / 10.0),
                    Q2 = g.Sum(x => (x.Isstemp2 - x.Solltemp2) / 10.0 * ((x.Isstemp2 - x.Solltemp2) / 10.0)),
                    T2 = g.LongCount(x => x.Isstemp2 - x.Solltemp2 <= 50 && x.Solltemp2 - x.Isstemp2 <= 50),
                    K2 = g.LongCount(x => x.Solltemp2 - x.Isstemp2 > 50),
                    W2 = g.LongCount(x => x.Isstemp2 - x.Solltemp2 > 50)
                })
                .ToList();

            // Histogramm in 2-K-Klassen (Rohwert 1/10 °C → Klasse = floor(Δ / 20))
            var klassen1 = basis.GroupBy(x => new { x.MaschinenId, K = (int)Math.Floor((x.Isstemp1 - x.Solltemp1) / 20.0) })
                .Select(g => new { g.Key.MaschinenId, g.Key.K, N = g.LongCount() }).ToList();
            var klassen2 = basis.GroupBy(x => new { x.MaschinenId, K = (int)Math.Floor((x.Isstemp2 - x.Solltemp2) / 20.0) })
                .Select(g => new { g.Key.MaschinenId, g.Key.K, N = g.LongCount() }).ToList();

            int Klasse(int k) => (int)(Math.Clamp(k, -15, 14) * Regelguete.Klasse);   // Ränder sammeln Ausreißer

            var ergebnis = new List<RegelgueteMaschine>();
            foreach (var maschine in summen.Select(x => x.MaschinenId).Distinct().OrderBy(x => x))
            {
                var m = new RegelgueteMaschine { Maschine = namen.TryGetValue(maschine, out var n) ? n : $"Maschine {maschine}" };
                var programme = new Dictionary<string, (Regelguete Form, Regelguete Siegel)>();
                foreach (var z in summen.Where(x => x.MaschinenId == maschine))
                {
                    var name = ProgrammnamenHelper.GetName(maschine, z.PRnummer);
                    name = string.IsNullOrWhiteSpace(name) ? $"Programm {z.PRnummer}" : name.Trim();
                    var form = new Regelguete { N = z.N, Summe = z.S1, Quadratsumme = z.Q1, InToleranz5 = z.T1, ZuKalt = z.K1, ZuWarm = z.W1 };
                    var siegel = new Regelguete { N = z.N, Summe = z.S2, Quadratsumme = z.Q2, InToleranz5 = z.T2, ZuKalt = z.K2, ZuWarm = z.W2 };
                    m.Form.Hinzufuegen(form);
                    m.Siegel.Hinzufuegen(siegel);
                    if (!programme.TryGetValue(name, out var p)) programme[name] = p = (new Regelguete(), new Regelguete());
                    p.Form.Hinzufuegen(form);
                    p.Siegel.Hinzufuegen(siegel);
                }
                foreach (var k in klassen1.Where(x => x.MaschinenId == maschine))
                    m.Form.Klassen[Klasse(k.K)] = m.Form.Klassen.GetValueOrDefault(Klasse(k.K)) + k.N;
                foreach (var k in klassen2.Where(x => x.MaschinenId == maschine))
                    m.Siegel.Klassen[Klasse(k.K)] = m.Siegel.Klassen.GetValueOrDefault(Klasse(k.K)) + k.N;

                m.Programme = programme.Select(p => (p.Key, p.Value.Form, p.Value.Siegel))
                    .OrderByDescending(p => p.Item2.N).ToList();
                ergebnis.Add(m);
            }
            return ergebnis;
        }

        // ─────────────────────────────────────────────────────────────────────
        // JSON-Endpoint fuer das Analyse-Dashboard
        //
        // GET /TemperaturDaten/GetChartData
        // GET /TemperaturDaten/GetChartData?datumVon=2024-01-25&datumBis=2026-02-25
        // GET /TemperaturDaten/GetChartData?datumVon=25.01.2024&datumBis=25.02.2026&maschinenId=3
        //
        // Akzeptiert: yyyy-MM-dd (ISO), dd.MM.yyyy (DE), dd/MM/yyyy, MM/dd/yyyy
        // ─────────────────────────────────────────────────────────────────────
        [HttpGet]
        public IActionResult GetChartData(string? datumVon, string? datumBis, long? maschinenId)
        {
            // ── 1. Cookie-Filter als Basis ─────────────────────────────────────
            FilterModelView model = GetFilterModelViewCookie();

            // ── 2. Query-String ueberschreibt Cookie wenn vorhanden ─────────────
            if (!string.IsNullOrWhiteSpace(datumVon))
            {
                var parsed = ParseDatum(datumVon);
                if (parsed.HasValue) model.DatumVon = parsed.Value;
            }

            if (!string.IsNullOrWhiteSpace(datumBis))
            {
                var parsed = ParseDatum(datumBis);
                if (parsed.HasValue) model.DatumBis = parsed.Value;
            }

            if (maschinenId.HasValue && maschinenId.Value >= 0)
                model.MaschinenId = maschinenId.Value;

            // ── 3. Sicherheits-Check: Datum plausibel? ─────────────────────────
            //
            //  FIX: Alter Code hatte  DatumVon >= DatumBis als Fallback-Bedingung.
            //       Das hat 1-Tages-Filter (Von = Bis = heute) faelschlicherweise
            //       auf "letzte 30 Tage" umgestellt.
            //       Neu: nur Fallback wenn Datum wirklich ungesetzt (default) ist.
            //
            bool vonUngesetzt = model.DatumVon == default || model.DatumVon == DateTime.MinValue;
            bool bisUngesetzt = model.DatumBis == default || model.DatumBis == DateTime.MinValue;

            if (vonUngesetzt && bisUngesetzt)
            {
                // Noch gar kein Filter gesetzt -> letzte 30 Tage als Standardwert
                model.DatumBis = DateTime.Today;
                model.DatumVon = DateTime.Today.AddDays(-30);
            }
            else if (vonUngesetzt)
            {
                model.DatumVon = model.DatumBis.AddDays(-30);
            }
            else if (bisUngesetzt)
            {
                model.DatumBis = DateTime.Today;
            }

            // Wenn Von > Bis: tauschen statt Fehler
            if (model.DatumVon > model.DatumBis)
                (model.DatumVon, model.DatumBis) = (model.DatumBis, model.DatumVon);

            // Zeit-Anteil normalisieren (nur Datum zaehlt)
            var vonStart  = model.DatumVon.Date;
            var bisEnd    = model.DatumBis.Date.AddHours(23).AddMinutes(59).AddSeconds(59);

            // ── 4. Datenbankabfrage ────────────────────────────────────────────
            var aktiveIds = DropDownListHelper.GetAktiveMaschinen(_context).Select(m => m.Id).ToList();
            var query = _context.Temperaturdaten
                .AsNoTracking()
                .Include(x => x.Maschine)
                .Where(x => x.Timestamp >= vonStart && x.Timestamp < bisEnd.AddSeconds(1));

            if (model.MaschinenId > 0)
                query = query.Where(x => x.MaschinenId == model.MaschinenId);
            else
                query = query.Where(x => aktiveIds.Contains(x.MaschinenId));

            var list = query
                .OrderBy(x => x.Timestamp)
                .ToList();

            // ── 5. Downsampling: höchstens 500 Punkte, gleichmäßig über den Zeitraum verteilt.
            // Ceiling verhindert, dass z. B. 700 Datensätze versehentlich ungekürzt bleiben.
            // Je Maschine getrennt ausdünnen – sonst kann bei zwei Maschinen mit abwechselnden
            // Messpunkten eine Maschine komplett herausfallen (z. B. bei Schritt 2).
            int step = Math.Max(1, (int)Math.Ceiling(list.Count / 500.0));
            var sampled = list
                .GroupBy(x => x.MaschinenId)
                .SelectMany(g => g.Where((_, i) => i % step == 0))
                .OrderBy(x => x.Timestamp)
                .ToList();

            // ── 6. Einheit vereinheitlichen, BEVOR Diagramme oder Statistiken berechnet werden.
            // REGEL (siehe SiteHelper): NUR Isstemp2 wird IMMER durch 10 geteilt.
            // Solltemp1, Isstemp1 und Solltemp2 bleiben unverändert.

            var chartPoints = sampled.Select(x =>
            {
                double soll1 = SiteHelper.TemperaturGrad(x.Solltemp1);
                double ist1 = SiteHelper.TemperaturGrad(x.Isstemp1);
                double soll2 = SiteHelper.TemperaturGrad(x.Solltemp2);
                double ist2 = SiteHelper.Isstemp2Grad(x.Isstemp2);      // ÷ 10

                return new
                {
                    t = x.Timestamp.ToString("dd.MM HH:mm:ss"),
                    maschinenId = x.MaschinenId,
                    maschine = x.Maschine?.Bezeichnung ?? $"Maschine {x.MaschinenId}",
                    soll1,
                    ist1,
                    fehler1 = ist1 - soll1,
                    soll2,
                    ist2,
                    fehler2 = ist2 - soll2
                };
            }).ToList();

            // ── 7. Statistik in °C berechnen, nicht auf den gespeicherten Rohwerten.
            var f1 = sampled.Select(x => SiteHelper.TemperaturGrad(x.Isstemp1)
                                      - SiteHelper.TemperaturGrad(x.Solltemp1)).ToList();
            var f2 = sampled.Select(x => SiteHelper.Isstemp2Grad(x.Isstemp2)      // ÷ 10
                                      - SiteHelper.TemperaturGrad(x.Solltemp2)).ToList();

            return Json(new
            {
                punkte    = chartPoints,
                statistik = new
                {
                    kanal1 = BerechneStatistik(f1),
                    kanal2 = BerechneStatistik(f2)
                },
                debug = new
                {
                    datumVonVerwendet     = model.DatumVon.ToString("dd.MM.yyyy"),
                    datumBisVerwendet     = model.DatumBis.ToString("dd.MM.yyyy"),
                    maschinenIdFilter     = model.MaschinenId,
                    gesamtPunkteDatenbank = list.Count,
                    dargestelltePunkte    = sampled.Count,
                    empfangenDatumVon     = datumVon ?? "(aus Cookie)",
                    empfangenDatumBis     = datumBis ?? "(aus Cookie)"
                }
            });
        }

        // ─────────────────────────────────────────────────────────────────────
        // Robustes Datum-Parsing
        // Unterstuetzt: yyyy-MM-dd / dd.MM.yyyy / dd/MM/yyyy / MM/dd/yyyy
        // ─────────────────────────────────────────────────────────────────────
        private static DateTime? ParseDatum(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return null;
            input = input.Trim();

            string[] formate =
            [
                "yyyy-MM-dd",             // ISO  -- von JavaScript
                "dd.MM.yyyy",             // DE   -- von Dropdowns
                "d.M.yyyy",               // DE kurz (1.1.2024)
                "d.MM.yyyy",              // DE gemischt
                "dd.M.yyyy",              // DE gemischt
                "dd/MM/yyyy",             // AT
                "d/M/yyyy",
                "MM/dd/yyyy",             // US
                "M/d/yyyy",
                "yyyy.MM.dd",
                "dd-MM-yyyy",
                "yyyy-MM-ddTHH:mm:ss",    // ISO mit Zeit
                "yyyy-MM-ddTHH:mm:ssZ",
            ];

            // Erst Deutsch versuchen (dd.MM bevorzugt vor MM/dd)
            if (DateTime.TryParseExact(input, formate,
                    new CultureInfo("de-DE"), DateTimeStyles.None, out var deResult))
                return deResult.Date;

            // Dann InvariantCulture (deckt ISO ab)
            if (DateTime.TryParseExact(input, formate,
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var invResult))
                return invResult.Date;

            // Generischer Fallback
            if (DateTime.TryParse(input, new CultureInfo("de-DE"),
                    DateTimeStyles.None, out var fallback))
                return fallback.Date;

            return null;
        }

        // ─────────────────────────────────────────────────────────────────────
        // Statistik-Kennzahlen berechnen
        // ─────────────────────────────────────────────────────────────────────
        private static object BerechneStatistik(List<double> fehler)
        {
            if (fehler.Count == 0)
                return new { bias = 0.0, rmse = 0.0, std = 0.0, maxFehler = 0.0, anzahl = 0 };

            int    n        = fehler.Count;
            double bias     = fehler.Average();
            double rmse     = Math.Sqrt(fehler.Select(f => f * f).Average());
            double variance = fehler.Select(f => Math.Pow(f - bias, 2)).Average();
            double std      = Math.Sqrt(variance);
            double maxAbs   = fehler.Select(Math.Abs).Max();

            return new
            {
                bias      = Math.Round(bias,   3),
                rmse      = Math.Round(rmse,   3),
                std       = Math.Round(std,    3),
                maxFehler = Math.Round(maxAbs, 3),
                anzahl    = n
            };
        }
    }
}
