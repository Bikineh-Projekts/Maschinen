using MaschinenDataein.Controllers.Model;
using MaschinenDataein.Helper;
using MaschinenDataein.Models;
using MaschinenDataein.Models.ModelView;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MaschinenDataein.Controllers
{
    /// <summary>
    /// Energieauswertung je Tag, Maschine und Programm.
    /// Weg A (Heizung): Heizleistung aus der Werkzeugtemperatur × Laufzeit.
    /// Weg B (Folie):   Wärme, die die Folie je Takt aufnimmt (m · c · ΔT) × Takte.
    /// Alle Annahmen stehen in <see cref="EnergieAnnahmen"/>.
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
            var filter = GetFilterModelViewCookie();
            SetViewBagFilter(filter);

            var model = new EnergieModelView { Von = filter.DatumVon.Date, Bis = filter.DatumBis.Date };

            try
            {
                var aktive = DropDownListHelper.GetAktiveMaschinen(_context);
                var aktiveIds = aktive.Select(m => m.Id).ToList();
                var namen = aktive.ToDictionary(m => m.Id, m => m.Bezeichnung);
                var ids = filter.MaschinenId > 0 ? new List<long> { filter.MaschinenId } : aktiveIds;

                var zeilen = new Dictionary<(DateTime Tag, long Maschine, int Programm), EnergieZeile>();
                EnergieZeile Zeile(DateTime tag, long maschinenId, int prnummer)
                {
                    var schluessel = (tag.Date, maschinenId, prnummer);
                    if (!zeilen.TryGetValue(schluessel, out var z))
                    {
                        var name = ProgrammnamenHelper.GetName(maschinenId, prnummer);
                        z = new EnergieZeile
                        {
                            Tag = tag.Date,
                            MaschinenId = maschinenId,
                            Maschine = namen.TryGetValue(maschinenId, out var m) ? m : $"Maschine {maschinenId}",
                            PRnummer = prnummer,
                            Programm = string.IsNullOrWhiteSpace(name) ? $"Programm {prnummer}" : name.Trim()
                        };
                        zeilen[schluessel] = z;
                    }
                    return z;
                }

                // ── 1. Temperaturen: Mittelwerte, Abweichungen, Laufzeit und Heizenergie (Weg A) ──
                var temperaturen = _context.Temperaturdaten.AsNoTracking()
                    .ImZeitraum(filter.DatumVon, filter.DatumBis)
                    .FuerAktiveMaschinen(filter.MaschinenId, aktiveIds)
                    .OrderBy(x => x.MaschinenId).ThenBy(x => x.Timestamp)
                    .Select(x => new { x.MaschinenId, x.Timestamp, x.PRnummer, x.Solltemp1, x.Isstemp1, x.Solltemp2, x.Isstemp2 })
                    .AsAsyncEnumerable();

                long? vorherMaschine = null;
                DateTime vorherZeit = default;
                (EnergieZeile Zeile, double Ist1, double Ist2)? vorher = null;
                var maxLuecke = EnergieAnnahmen.MaxLueckeMinuten * 60;

                await foreach (var t in temperaturen.WithCancellation(ct))
                {
                    // Skalierung zentral über SiteHelper (Isstemp2 ÷ 10)
                    var soll1 = (double)SiteHelper.Temperatur(t.Solltemp1);
                    var ist1 = (double)SiteHelper.Temperatur(t.Isstemp1);
                    var soll2 = (double)SiteHelper.Temperatur(t.Solltemp2);
                    var ist2 = (double)SiteHelper.Isstemp2(t.Isstemp2);

                    var z = Zeile(t.Timestamp, t.MaschinenId, t.PRnummer);
                    z.Messwerte++;
                    z.SummeSoll1 += soll1;
                    z.SummeIst1 += ist1;
                    z.SummeSoll2 += soll2;
                    z.SummeIst2 += ist2;

                    foreach (var abw in new[] { Math.Abs(ist1 - soll1), Math.Abs(ist2 - soll2) })
                    {
                        z.SummeAbsAbweichung += abw;
                        z.MaxAbsAbweichung = Math.Max(z.MaxAbsAbweichung, abw);
                        if (abw <= EnergieAnnahmen.ToleranzK) z.InToleranz++;
                    }

                    // Die Zeit bis zum nächsten Messwert gehört zum vorherigen Messwert (dessen Programm und Temperatur)
                    if (vorher is { } v && vorherMaschine == t.MaschinenId)
                    {
                        var dt = (t.Timestamp - vorherZeit).TotalSeconds;
                        if (dt > 0 && dt <= maxLuecke)
                        {
                            v.Zeile.BetriebsSekunden += dt;
                            v.Zeile.HeizenergieFormKj += EnergieAnnahmen.Heizleistung(EnergieAnnahmen.HeizleistungFormKw, v.Ist1) * dt;
                            v.Zeile.HeizenergieSiegelKj += EnergieAnnahmen.Heizleistung(EnergieAnnahmen.HeizleistungSiegelKw, v.Ist2) * dt;
                        }
                    }

                    vorher = (z, ist1, ist2);
                    vorherMaschine = t.MaschinenId;
                    vorherZeit = t.Timestamp;
                }

                // ── 2. Takte und Packungen: Differenzen der SPS-Zähler ──
                var start = filter.DatumVon.Date;
                var ende = filter.DatumBis.Date.AddDays(1);
                foreach (var id in ids)
                {
                    var stand = await _context.Leistungsdaten.AsNoTracking()
                        .Where(x => x.MaschinenId == id && x.Timestamp < start)
                        .OrderByDescending(x => x.Timestamp).ThenByDescending(x => x.Id)
                        .Select(x => new { x.Packungszaeler, x.Maschinentakte })
                        .FirstOrDefaultAsync(ct);

                    int? vorPackungen = stand?.Packungszaeler;
                    int? vorTakte = stand?.Maschinentakte;

                    var werte = await _context.Leistungsdaten.AsNoTracking()
                        .Where(x => x.MaschinenId == id && x.Timestamp >= start && x.Timestamp < ende)
                        .OrderBy(x => x.Timestamp).ThenBy(x => x.Id)
                        .Select(x => new { x.Timestamp, x.PRnummer, x.Packungszaeler, x.Maschinentakte })
                        .ToListAsync(ct);

                    foreach (var w in werte)
                    {
                        var z = Zeile(w.Timestamp, id, w.PRnummer);
                        z.Takte += Delta(vorTakte, w.Maschinentakte);
                        z.Packungen += Delta(vorPackungen, w.Packungszaeler);
                        vorTakte = w.Maschinentakte;
                        vorPackungen = w.Packungszaeler;
                    }
                }

                // ── 3. Abzuglänge je Maschine und Programm (Rohwert in 1/10 mm) ──
                var abzuege = await _context.Abzugsdaten.AsNoTracking()
                    .ImZeitraum(filter.DatumVon, filter.DatumBis)
                    .FuerAktiveMaschinen(filter.MaschinenId, aktiveIds)
                    .GroupBy(x => new { x.MaschinenId, x.PRnummer })
                    .Select(g => new { g.Key.MaschinenId, g.Key.PRnummer, Mittel = g.Average(x => (double)x.Abzuglaenge) })
                    .ToListAsync(ct);

                foreach (var z in zeilen.Values)
                {
                    var a = abzuege.FirstOrDefault(x => x.MaschinenId == z.MaschinenId && x.PRnummer == z.PRnummer);
                    if (a != null && a.Mittel > 0)
                    {
                        z.AbzugM = a.Mittel / 10.0 / 1000.0;
                        z.AbzugGeschaetzt = false;
                    }
                }

                model.Zeilen = zeilen.Values
                    .Where(z => z.HatTemperatur || z.Takte > 0)
                    .OrderByDescending(z => z.Tag).ThenBy(z => z.Maschine).ThenBy(z => z.Programm)
                    .ToList();

                model.Programme = model.Zeilen
                    .GroupBy(z => new { z.Maschine, z.Programm })
                    .Select(g =>
                    {
                        var n = g.Sum(z => z.Messwerte);
                        return new EnergieProgramm
                        {
                            Maschine = g.Key.Maschine,
                            Programm = g.Key.Programm,
                            Betriebsstunden = g.Sum(z => z.Betriebsstunden),
                            Takte = g.Sum(z => z.Takte),
                            Packungen = g.Sum(z => z.Packungen),
                            HeizenergieKj = g.Sum(z => z.HeizenergieKj),
                            FolienwaermeKj = g.Sum(z => z.FolienwaermeKj),
                            Soll1 = n > 0 ? g.Sum(z => z.SummeSoll1) / n : 0,
                            Ist1 = n > 0 ? g.Sum(z => z.SummeIst1) / n : 0,
                            Soll2 = n > 0 ? g.Sum(z => z.SummeSoll2) / n : 0,
                            Ist2 = n > 0 ? g.Sum(z => z.SummeIst2) / n : 0,
                            MittelAbsAbweichung = n > 0 ? g.Sum(z => z.SummeAbsAbweichung) / (2.0 * n) : 0,
                            MaxAbsAbweichung = g.Max(z => z.MaxAbsAbweichung),
                            AnteilInToleranz = n > 0 ? g.Sum(z => z.InToleranz) * 100.0 / (2.0 * n) : 0
                        };
                    })
                    .OrderByDescending(p => p.HeizenergieKj)
                    .ToList();

                if (!model.HatDaten)
                {
                    model.LetzteDaten = await _context.Temperaturdaten.AsNoTracking()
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
