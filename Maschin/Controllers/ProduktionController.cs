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
                    .Select(g => new { MaschinenId = g.Key, Ist1 = g.Average(x => (double)x.Isstemp1), Ist2 = g.Average(x => (double)x.Isstemp2) })
                    .ToListAsync(ct);
                var ersatzJeMaschine = ersatz.ToDictionary(
                    e => e.MaschinenId,
                    e => ((double)SiteHelper.Realistisch((decimal)e.Ist1),
                          (double)SiteHelper.Realistisch((decimal)e.Ist2 / SiteHelper.Isstemp2Teiler)));

                // ── Gemessene Temperaturen im Zeitraum, je Maschine zeitlich sortiert ──
                var temperaturen = (await _context.Temperaturdaten.AsNoTracking()
                        .ImZeitraum(filter.DatumVon, filter.DatumBis)
                        .Where(x => ids.Contains(x.MaschinenId))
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
