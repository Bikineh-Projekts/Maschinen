using MaschinenDataein.Controllers.Model;
using MaschinenDataein.Helper;
using MaschinenDataein.Models;
using MaschinenDataein.Models.ModelView;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MaschinenDataein.Controllers
{
    /// <summary>
    /// Energie je Monat, Maschine und Programm: Heizleistung aus der Werkzeugtemperatur × Laufzeit,
    /// dazu der heiße Stillstand (Wo geht Energie verloren?). Alle Annahmen stehen in <see cref="EnergieAnnahmen"/>.
    /// </summary>
    public class EnergieController : ControllerModel
    {
        private readonly ILogger<EnergieController> _logger;

        public EnergieController(MaschinenDbContext context, ILogger<EnergieController> logger)
            : base(context, "Energie")
        {
            _logger = logger;
        }

        public async Task<IActionResult> Index(CancellationToken ct)
        {
            _actionName = "Index";
            var gespeichert = SessionHelper.GetCustomObjectFromSession<FilterModelView>(HttpContext.Session, $"{_searchString}{_controllerName}{_actionName}");
            var filter = gespeichert ?? new FilterModelView(_actionName, _controllerName);

            // Auswertung ist monatlich: Zeitraum immer auf ganze Monate erweitern.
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

            var model = new EnergieModelView { Von = filter.DatumVon.Date, Bis = filter.DatumBis.Date };

            try
            {
                var aktive = DropDownListHelper.GetAktiveMaschinen(_context);
                var aktiveIds = aktive.Select(m => m.Id).ToList();
                var namen = aktive.ToDictionary(m => m.Id, m => m.Bezeichnung);
                var ids = filter.MaschinenId > 0 ? new List<long> { filter.MaschinenId } : aktiveIds;
                string MaschinenName(long id) => namen.TryGetValue(id, out var n) ? n : $"Maschine {id}";

                // Eine Zeile je Monat, Maschine und Programm (gleiche Namen verschiedener Programmnummern zusammen)
                var zeilen = new Dictionary<(DateTime Monat, long Maschine, string Programm), EnergieZeile>();
                EnergieZeile Zeile(DateTime zeit, long maschinenId, int prnummer)
                {
                    var programm = ProgrammnamenHelper.NameOderNummer(maschinenId, prnummer);
                    var monat = new DateTime(zeit.Year, zeit.Month, 1);
                    if (!zeilen.TryGetValue((monat, maschinenId, programm), out var z))
                    {
                        z = new EnergieZeile { Tag = monat, MaschinenId = maschinenId, Maschine = MaschinenName(maschinenId), Programm = programm };
                        zeilen[(monat, maschinenId, programm)] = z;
                    }
                    return z;
                }

                var start = filter.DatumVon.Date;
                var ende = filter.DatumBis.Date.AddDays(1);

                // ── 1. Gemessene Ist-Temperaturen im Zeitraum ──
                var temperaturen = _context.Temperaturdaten.AsNoTracking()
                    .ImZeitraum(filter.DatumVon, filter.DatumBis)
                    .FuerAktiveMaschinen(filter.MaschinenId, aktiveIds)
                    .Where(x => x.Isstemp1 >= SiteHelper.IstMin && x.Isstemp1 <= SiteHelper.IstMax
                             && x.Isstemp2 >= SiteHelper.IstMin && x.Isstemp2 <= SiteHelper.IstMax)
                    .Select(x => new { x.MaschinenId, x.Timestamp, x.PRnummer, x.Isstemp1, x.Isstemp2 })
                    .AsAsyncEnumerable();

                await foreach (var t in temperaturen.WithCancellation(ct))
                {
                    var z = Zeile(t.Timestamp, t.MaschinenId, t.PRnummer);
                    z.Messwerte++;
                    z.SummeIst1 += (double)SiteHelper.Grad(t.Isstemp1);
                    z.SummeIst2 += (double)SiteHelper.Grad(t.Isstemp2);
                }

                // ── 2. Ersatztemperatur je Maschine: Mittel aller jemals gemessenen Ist-Werte ──
                //    (Temperaturen werden nur zeitweise erfasst; ohne Messung im Monat wird damit gerechnet)
                var ersatz = (await _context.Temperaturdaten.AsNoTracking()
                        .Where(x => ids.Contains(x.MaschinenId))
                        .GroupBy(x => x.MaschinenId)
                        .Select(g => new
                        {
                            MaschinenId = g.Key,
                            Ist1 = g.Average(x => x.Isstemp1 >= SiteHelper.IstMin && x.Isstemp1 <= SiteHelper.IstMax ? (double?)x.Isstemp1 : null),
                            Ist2 = g.Average(x => x.Isstemp2 >= SiteHelper.IstMin && x.Isstemp2 <= SiteHelper.IstMax ? (double?)x.Isstemp2 : null)
                        })
                        .ToListAsync(ct))
                    .Where(e => e.Ist1.HasValue && e.Ist2.HasValue)
                    .ToDictionary(e => e.MaschinenId, e => (Form: e.Ist1!.Value / 10.0, Siegel: e.Ist2!.Value / 10.0));

                // ── 3. Laufzeit, Takte, Packungen und heißer Stillstand aus den Leistungsdaten ──
                //    Laufzeit: Zeit zwischen zwei Datensätzen, wenn dazwischen getaktet wurde und die Lücke ≤ 10 Min. ist.
                var verlust = model.Verlust;
                var maxLuecke = EnergieAnnahmen.MaxLueckeMinuten * 60;
                foreach (var id in ids)
                {
                    var warmhalteKw = ersatz.TryGetValue(id, out var et)
                        ? EnergieAnnahmen.HeizleistungBeide(et.Form, et.Siegel)
                        : EnergieAnnahmen.HeizleistungBeide(100, 160);

                    var stand = await _context.Leistungsdaten.AsNoTracking()
                        .Where(x => x.MaschinenId == id && x.Timestamp < start)
                        .OrderByDescending(x => x.Timestamp).ThenByDescending(x => x.Id)
                        .Select(x => new { x.Timestamp, x.Packungszaeler, x.Maschinentakte })
                        .FirstOrDefaultAsync(ct);

                    int? vorPackungen = stand?.Packungszaeler;
                    int? vorTakte = stand?.Maschinentakte;
                    DateTime? vorZeit = stand?.Timestamp;
                    DateTime? letzterTakt = null;

                    var werte = await _context.Leistungsdaten.AsNoTracking()
                        .Where(x => x.MaschinenId == id && x.Timestamp >= start && x.Timestamp < ende)
                        .OrderBy(x => x.Timestamp).ThenBy(x => x.Id)
                        .Select(x => new { x.Timestamp, x.PRnummer, x.Packungszaeler, x.Maschinentakte })
                        .ToListAsync(ct);

                    foreach (var w in werte)
                    {
                        var z = Zeile(w.Timestamp, id, w.PRnummer);
                        var takte = Zaehler.Delta(vorTakte, w.Maschinentakte);
                        z.Takte += takte;
                        z.Packungen += Zaehler.Delta(vorPackungen, w.Packungszaeler);

                        if (vorZeit.HasValue && takte > 0)
                        {
                            var dt = (w.Timestamp - vorZeit.Value).TotalSeconds;
                            if (dt > 0 && dt <= maxLuecke)
                            {
                                z.BetriebsSekunden += dt;
                                verlust.ProduktionHinzufuegen(w.Timestamp, MaschinenName(id), dt);
                            }
                        }

                        // Heißer Stillstand: Lücke zwischen zwei Takten am selben Tag (über 10 Min., höchstens 4 Std.)
                        if (takte > 0)
                        {
                            verlust.Maschinentage.Add((id, w.Timestamp.Date));
                            if (letzterTakt is DateTime lt && lt.Date == w.Timestamp.Date)
                            {
                                var luecke = (w.Timestamp - lt).TotalMinutes;
                                if (luecke > EnergieAnnahmen.MaxLueckeMinuten && luecke <= EnergieAnnahmen.MaxStillstandMinuten)
                                    verlust.StillstandHinzufuegen(new Stillstand(id, lt, luecke, warmhalteKw), MaschinenName(id));
                            }
                            letzterTakt = w.Timestamp;
                        }

                        vorTakte = w.Maschinentakte;
                        vorPackungen = w.Packungszaeler;
                        vorZeit = w.Timestamp;
                    }
                }

                foreach (var z in zeilen.Values)
                {
                    if (ersatz.TryGetValue(z.MaschinenId, out var e))
                    {
                        z.ErsatzIst1 = e.Form;
                        z.ErsatzIst2 = e.Siegel;
                    }
                }

                model.Zeilen = zeilen.Values
                    .Where(z => z.Takte > 0)
                    .Where(z => programmFilter == null || z.Programm == programmFilter)
                    .OrderByDescending(z => z.Tag).ThenBy(z => z.Maschine).ThenBy(z => z.Programm)
                    .ToList();

                model.Programme = model.Zeilen
                    .GroupBy(z => new { z.Maschine, z.Programm })
                    .Select(g =>
                    {
                        var stunden = g.Sum(z => z.Betriebsstunden);
                        double? Mittel(Func<EnergieZeile, double?> wert)
                            => stunden > 0 && g.All(z => wert(z).HasValue) ? g.Sum(z => wert(z)!.Value * z.Betriebsstunden) / stunden : null;
                        return new EnergieProgramm
                        {
                            Maschine = g.Key.Maschine,
                            Programm = g.Key.Programm,
                            Betriebsstunden = stunden,
                            Packungen = g.Sum(z => z.Packungen),
                            HeizenergieKj = g.Sum(z => z.HeizenergieKj),
                            Form = Mittel(z => z.Form),
                            Siegel = Mittel(z => z.Siegel),
                            Gemessen = g.All(z => z.HatTemperatur)
                        };
                    })
                    .OrderByDescending(p => p.HeizenergieKj)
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
                _logger.LogError(ex, "Fehler bei der Energieauswertung");
                ViewBag.Fehler = "Die Energieauswertung konnte nicht geladen werden. Bitte später erneut versuchen.";
            }

            return View(model);
        }
    }
}
