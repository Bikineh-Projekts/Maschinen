using MaschinenDataein.Controllers.Model;
using MaschinenDataein.Helper;
using MaschinenDataein.Models;
using MaschinenDataein.Models.ModelView;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MaschinenDataein.Controllers
{
    /// <summary>
    /// Produktion je Programm: Produktionsläufe (von–bis), Packungen, Leistung je Stunde,
    /// geschätzte Heizenergie und Temperaturstabilität (MSE/RMSE) – kombiniert aus
    /// Leistungsdaten, Temperaturdaten und den Energie-Annahmen.
    /// </summary>
    public class ProduktionController : ControllerModel
    {
        private readonly ILogger<ProduktionController> _logger;

        public ProduktionController(MaschinenDbContext context, ILogger<ProduktionController> logger)
            : base(context, "Produktion")
        {
            _logger = logger;
        }

        public async Task<IActionResult> Index(CancellationToken ct)
        {
            _actionName = "Index";
            var gespeichert = SessionHelper.GetCustomObjectFromSession<FilterModelView>(HttpContext.Session, $"{_searchString}{_controllerName}{_actionName}");
            var filter = gespeichert ?? new FilterModelView(_actionName, _controllerName);

            // Auswertung monatlich: Zeitraum immer auf ganze Monate erweitern.
            // Ohne gespeicherten Filter: der Monat mit den neuesten Daten.
            if (gespeichert is null)
            {
                var neueste = await _context.Leistungsdaten.AsNoTracking().MaxAsync(x => (DateTime?)x.Timestamp, ct);
                if (neueste.HasValue) filter.DatumVon = filter.DatumBis = neueste.Value;
            }
            if (filter.DatumBis < filter.DatumVon) (filter.DatumVon, filter.DatumBis) = (filter.DatumBis, filter.DatumVon);
            filter.DatumVon = new DateTime(filter.DatumVon.Year, filter.DatumVon.Month, 1);
            filter.DatumBis = new DateTime(filter.DatumBis.Year, filter.DatumBis.Month, 1).AddMonths(1).AddDays(-1);
            SetViewBagFilter(filter);
            ViewBag.Programme = ProgrammnamenHelper.NamenFuer(DropDownListHelper.GetAktiveMaschinen(_context).Select(m => m.Id));
            var programmFilter = string.IsNullOrWhiteSpace(filter.Programm) ? null : filter.Programm.Trim();

            var model = new ProduktionModelView { Von = filter.DatumVon.Date, Bis = filter.DatumBis.Date };

            try
            {
                var aktive = DropDownListHelper.GetAktiveMaschinen(_context);
                var aktiveIds = aktive.Select(m => m.Id).ToList();
                var namen = aktive.ToDictionary(m => m.Id, m => m.Bezeichnung);
                var ids = filter.MaschinenId > 0 ? new List<long> { filter.MaschinenId } : aktiveIds;

                var start = filter.DatumVon.Date;
                var ende = filter.DatumBis.Date.AddDays(1);
                var maxLuecke = EnergieAnnahmen.MaxLueckeMinuten * 60;
                var neuerLauf = ProduktionsLauf.NeuerLaufNachMinuten * 60;

                string ProgrammName(long maschinenId, int prnummer)
                {
                    var name = ProgrammnamenHelper.GetName(maschinenId, prnummer);
                    return string.IsNullOrWhiteSpace(name) ? $"Programm {prnummer}" : name.Trim();
                }

                // ── Ersatztemperatur je Maschine (Mittel aller gemessenen Ist-Werte) ──
                var ersatz = await _context.Temperaturdaten.AsNoTracking()
                    .Where(x => ids.Contains(x.MaschinenId))
                    .GroupBy(x => x.MaschinenId)
                    .Select(g => new
                    {
                        MaschinenId = g.Key,
                        Ist1 = g.Average(x => x.Isstemp1 >= SiteHelper.IstMin && x.Isstemp1 <= SiteHelper.IstMax ? (double?)x.Isstemp1 : null),
                        Ist2 = g.Average(x => x.Isstemp2 >= SiteHelper.IstMin && x.Isstemp2 <= SiteHelper.IstMax ? (double?)x.Isstemp2 : null)
                    })
                    .ToListAsync(ct);
                var ersatzJeMaschine = ersatz.Where(e => e.Ist1.HasValue && e.Ist2.HasValue).ToDictionary(
                    e => e.MaschinenId,
                    e => ((double)SiteHelper.Realistisch((decimal)e.Ist1!.Value),
                          (double)SiteHelper.Realistisch((decimal)e.Ist2!.Value / SiteHelper.Isstemp2Teiler)));

                // ── Gemessene Temperaturen im Zeitraum, je Maschine zeitlich sortiert ──
                var temperaturen = (await _context.Temperaturdaten.AsNoTracking()
                        .ImZeitraum(filter.DatumVon, filter.DatumBis)
                        .Where(x => ids.Contains(x.MaschinenId))
                        .Where(x => x.Isstemp1 >= SiteHelper.IstMin && x.Isstemp1 <= SiteHelper.IstMax
                                 && x.Isstemp2 >= SiteHelper.IstMin && x.Isstemp2 <= SiteHelper.IstMax
                                 && x.Solltemp1 >= SiteHelper.SollMin && x.Solltemp1 <= SiteHelper.SollMax
                                 && x.Solltemp2 >= SiteHelper.SollMin && x.Solltemp2 <= SiteHelper.SollMax)
                        .OrderBy(x => x.Timestamp)
                        .Select(x => new { x.MaschinenId, x.Timestamp, x.Solltemp1, x.Isstemp1, x.Solltemp2, x.Isstemp2 })
                        .ToListAsync(ct))
                    .Select(t => new
                    {
                        t.MaschinenId,
                        t.Timestamp,
                        Soll1 = (double)SiteHelper.Temperatur(t.Solltemp1),
                        Ist1 = (double)SiteHelper.Temperatur(t.Isstemp1),
                        Soll2 = (double)SiteHelper.Temperatur(t.Solltemp2),
                        Ist2 = (double)SiteHelper.Isstemp2(t.Isstemp2)
                    })
                    .GroupBy(t => t.MaschinenId)
                    .ToDictionary(g => g.Key, g => g.ToList());

                // ── Produktionsläufe aus den Leistungsdaten ──
                var laeufe = new List<ProduktionsLauf>();
                foreach (var id in ids)
                {
                    var stand = await _context.Leistungsdaten.AsNoTracking()
                        .Where(x => x.MaschinenId == id && x.Timestamp < start)
                        .OrderByDescending(x => x.Timestamp).ThenByDescending(x => x.Id)
                        .Select(x => new { x.Timestamp, x.Packungszaeler, x.Maschinentakte })
                        .FirstOrDefaultAsync(ct);

                    int? vorPackungen = stand?.Packungszaeler;
                    int? vorTakte = stand?.Maschinentakte;
                    DateTime? vorZeit = stand?.Timestamp;

                    var werte = await _context.Leistungsdaten.AsNoTracking()
                        .Where(x => x.MaschinenId == id && x.Timestamp >= start && x.Timestamp < ende)
                        .OrderBy(x => x.Timestamp).ThenBy(x => x.Id)
                        .Select(x => new { x.Timestamp, x.PRnummer, x.Packungszaeler, x.Maschinentakte })
                        .ToListAsync(ct);

                    ProduktionsLauf? lauf = null;
                    foreach (var w in werte)
                    {
                        var programm = ProgrammName(id, w.PRnummer);
                        var luecke = vorZeit.HasValue ? (w.Timestamp - vorZeit.Value).TotalSeconds : double.MaxValue;

                        if (lauf == null || lauf.Programm != programm || lauf.Start.Date != w.Timestamp.Date || luecke > neuerLauf)
                        {
                            lauf = new ProduktionsLauf
                            {
                                MaschinenId = id,
                                Maschine = namen.TryGetValue(id, out var m) ? m : $"Maschine {id}",
                                Programm = programm,
                                Start = w.Timestamp,
                                Ende = w.Timestamp
                            };
                            if (ersatzJeMaschine.TryGetValue(id, out var e))
                            {
                                lauf.ErsatzIst1 = e.Item1;
                                lauf.ErsatzIst2 = e.Item2;
                            }
                            laeufe.Add(lauf);
                        }

                        var takte = Delta(vorTakte, w.Maschinentakte);
                        lauf.Takte += takte;
                        lauf.Packungen += Delta(vorPackungen, w.Packungszaeler);
                        lauf.Ende = w.Timestamp;
                        if (takte > 0 && luecke > 0 && luecke <= maxLuecke) lauf.LaufSekunden += luecke;

                        vorTakte = w.Maschinentakte;
                        vorPackungen = w.Packungszaeler;
                        vorZeit = w.Timestamp;
                    }
                }

                // ── Temperaturen den Läufen zuordnen (MSE = Mittel der quadrierten Abweichung Ist − Soll) ──
                foreach (var lauf in laeufe)
                {
                    if (!temperaturen.TryGetValue(lauf.MaschinenId, out var liste)) continue;
                    foreach (var t in liste.Where(t => t.Timestamp >= lauf.Start.AddMinutes(-1) && t.Timestamp <= lauf.Ende.AddMinutes(1)))
                    {
                        var abw1 = t.Ist1 - t.Soll1;
                        var abw2 = t.Ist2 - t.Soll2;
                        lauf.Messwerte++;
                        lauf.SummeIst1 += t.Ist1;
                        lauf.SummeIst2 += t.Ist2;
                        lauf.SummeAbw1 += abw1;
                        lauf.SummeAbw2 += abw2;
                        lauf.SummeQuadrat1 += abw1 * abw1;
                        lauf.SummeQuadrat2 += abw2 * abw2;
                    }
                }

                // ── Vorschlag: Programmreihenfolge als Glockenkurve der Siegeltemperatur (vor dem Programmfilter) ──
                var gemesseneSoll = (await _context.Temperaturdaten.AsNoTracking()
                        .Where(x => ids.Contains(x.MaschinenId))
                        .GroupBy(x => new { x.MaschinenId, x.PRnummer })
                        .Select(g => new
                        {
                            g.Key.MaschinenId,
                            g.Key.PRnummer,
                            Soll1 = g.Average(x => x.Solltemp1 >= SiteHelper.SollMin && x.Solltemp1 <= SiteHelper.SollMax ? (double?)x.Solltemp1 : null),
                            Soll2 = g.Average(x => x.Solltemp2 >= SiteHelper.SollMin && x.Solltemp2 <= SiteHelper.SollMax ? (double?)x.Solltemp2 : null)
                        })
                        .ToListAsync(ct))
                    .Where(x => x.Soll1.HasValue && x.Soll2.HasValue)
                    .GroupBy(x => (x.MaschinenId, Programm: ProgrammName(x.MaschinenId, x.PRnummer)))
                    .ToDictionary(g => g.Key, g => (
                        Form: (double)SiteHelper.Realistisch((decimal)g.Average(x => x.Soll1!.Value)),
                        Siegel: (double)SiteHelper.Realistisch((decimal)g.Average(x => x.Soll2!.Value))));

                ((double Form, double Siegel) Temp, bool Gemessen)? SollFuer(long maschinenId, string programm)
                {
                    if (gemesseneSoll.TryGetValue((maschinenId, programm), out var g)) return (g, true);
                    if (ProgrammTemperaturen.Annahme(programm) is { } annahme) return (annahme, ProgrammTemperaturen.AusMessdaten(programm));
                    return null;
                }

                foreach (var id in ids)
                {
                    var vorschlag = BaueVorschlag(
                        namen.TryGetValue(id, out var mName) ? mName : $"Maschine {id}",
                        laeufe.Where(l => l.MaschinenId == id && (l.Packungen > 0 || l.Takte > 0)).ToList(),
                        programm => SollFuer(id, programm));
                    if (vorschlag != null) model.Vorschlaege.Add(vorschlag);
                }

                model.Laeufe = laeufe
                    .Where(l => l.Packungen > 0 || l.Takte > 0)
                    .Where(l => programmFilter == null || l.Programm == programmFilter)
                    .OrderByDescending(l => l.Start)
                    .ToList();

                model.Programme = model.Laeufe
                    .GroupBy(l => new { l.Maschine, l.Programm })
                    .Select(g => new ProgrammLeistung
                    {
                        Maschine = g.Key.Maschine,
                        Programm = g.Key.Programm,
                        Laeufe = g.Count(),
                        Tage = g.Select(l => l.Start.Date).Distinct().Count(),
                        ErsterStart = g.Min(l => l.Start),
                        LetztesEnde = g.Max(l => l.Ende),
                        Laufstunden = g.Sum(l => l.Laufstunden),
                        Takte = g.Sum(l => l.Takte),
                        Packungen = g.Sum(l => l.Packungen),
                        HeizenergieKj = g.Sum(l => l.HeizenergieKj ?? 0),
                        EnergieGeschaetzt = g.Any(l => l.TemperaturGeschaetzt),
                        Messwerte = g.Sum(l => l.Messwerte),
                        SummeQuadrat1 = g.Sum(l => l.SummeQuadrat1),
                        SummeQuadrat2 = g.Sum(l => l.SummeQuadrat2)
                    })
                    .OrderByDescending(p => p.Packungen)
                    .ToList();

                if (!model.HatDaten)
                {
                    model.LetzteDaten = await _context.Leistungsdaten.AsNoTracking()
                        .Where(x => aktiveIds.Contains(x.MaschinenId))
                        .MaxAsync(x => (DateTime?)x.Timestamp, ct);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                _logger.LogError(ex, "Fehler bei der Produktionsauswertung");
                ViewBag.Fehler = "Die Produktionsauswertung konnte nicht geladen werden. Bitte später erneut versuchen.";
            }

            return View(model);
        }

        /// <summary>
        /// Reihenfolge-Vorschlag einer Maschine: Programme nach Siegel-Solltemperatur aufsteigend sortieren und
        /// abwechselnd links und rechts anordnen → kühl beginnen, heiß in der Mitte, kühl enden (Glockenkurve).
        /// Blocklänge = Ø Laufzeit des Programms je Produktionstag.
        /// </summary>
        private static ReihenfolgeVorschlag? BaueVorschlag(
            string maschine,
            List<ProduktionsLauf> laeufe,
            Func<string, ((double Form, double Siegel) Temp, bool Gemessen)?> soll)
        {
            if (laeufe.Count == 0) return null;
            var tage = laeufe.Select(l => l.Start.Date).Distinct().ToList();

            var schritte = laeufe
                .GroupBy(l => l.Programm)
                .Select(g => (Programm: g.Key, Laufstunden: g.Sum(l => l.Laufstunden), Soll: soll(g.Key)))
                .Where(x => x.Soll.HasValue)
                .Select(x => new VorschlagSchritt
                {
                    Programm = x.Programm,
                    SiegelSoll = x.Soll!.Value.Temp.Siegel,
                    FormSoll = x.Soll.Value.Temp.Form,
                    Gemessen = x.Soll.Value.Gemessen,
                    DauerStunden = Math.Max(0.25, x.Laufstunden / Math.Max(1, tage.Count))
                })
                .OrderBy(x => x.SiegelSoll)
                .ToList();
            if (schritte.Count == 0) return null;

            var plan = Glocke(schritte);
            var t = ReihenfolgeVorschlag.SchichtBeginn;
            foreach (var s in plan)
            {
                s.StartStunde = t;
                t += s.DauerStunden;
            }

            // Normalverteilung über die Zeit: Gewicht = Temperatur über dem kühlsten Programm × Dauer
            var tMin = plan.Min(s => s.SiegelSoll);
            var gewichte = plan.Select(s => (Mitte: s.StartStunde + s.DauerStunden / 2, W: (s.SiegelSoll - tMin + 1) * s.DauerStunden)).ToList();
            var summe = gewichte.Sum(g => g.W);
            var mu = gewichte.Sum(g => g.W * g.Mitte) / summe;
            var sigma = Math.Sqrt(gewichte.Sum(g => g.W * (g.Mitte - mu) * (g.Mitte - mu)) / summe);

            // Verteilung der Temperaturen (nach Laufzeit gewichtet)
            var dauer = plan.Sum(s => s.DauerStunden);
            var mittelK = plan.Sum(s => s.SiegelSoll * s.DauerStunden) / dauer;
            var sigmaK = Math.Sqrt(plan.Sum(s => s.DauerStunden * Math.Pow(s.SiegelSoll - mittelK, 2)) / dauer);

            // Temperatursprünge je Tag: tatsächliche Reihenfolge gegen Glocken-Reihenfolge derselben Programme
            var temperatur = schritte.ToDictionary(s => s.Programm, s => s.SiegelSoll);
            double ist = 0, vorschlag = 0;
            foreach (var tag in tage)
            {
                var folge = laeufe.Where(l => l.Start.Date == tag && temperatur.ContainsKey(l.Programm))
                                  .OrderBy(l => l.Start).Select(l => temperatur[l.Programm]).ToList();
                ist += Spruenge(folge);
                vorschlag += Spruenge(Glocke(folge.Distinct().OrderBy(x => x).ToList()));
            }

            return new ReihenfolgeVorschlag
            {
                Maschine = maschine,
                Schritte = plan,
                Mu = mu,
                Sigma = Math.Max(0.5, sigma),
                MittelK = mittelK,
                SigmaK = sigmaK,
                SpruengeIst = ist / tage.Count,
                SpruengeVorschlag = vorschlag / tage.Count,
                Tage = tage.Count
            };
        }

        /// <summary>Aufsteigend sortierte Liste abwechselnd links/rechts anordnen: kleinste Werte außen, größte in der Mitte.</summary>
        private static List<T> Glocke<T>(List<T> aufsteigend)
        {
            var links = new List<T>();
            var rechts = new List<T>();
            for (int i = 0; i < aufsteigend.Count; i++) (i % 2 == 0 ? links : rechts).Add(aufsteigend[i]);
            rechts.Reverse();
            return links.Concat(rechts).ToList();
        }

        /// <summary>Summe der Temperaturänderungen |ΔT| zwischen aufeinanderfolgenden Werten.</summary>
        private static double Spruenge(IEnumerable<double> folge)
        {
            double summe = 0;
            double? vorher = null;
            foreach (var t in folge)
            {
                if (vorher.HasValue) summe += Math.Abs(t - vorher.Value);
                vorher = t;
            }
            return summe;
        }

        /// <summary>Differenz zweier Zählerstände; bei Zähler-Reset zählt der neue Stand. Ohne Vorwert: 0.</summary>
        private static long Delta(int? vorher, int aktuell)
        {
            if (!vorher.HasValue) return 0;
            var neu = Math.Max(0, aktuell);
            var alt = Math.Max(0, vorher.Value);
            return neu >= alt ? (long)neu - alt : neu;
        }
    }
}
