using MaschinenDataein.Controllers.Model;
using MaschinenDataein.Helper;
using MaschinenDataein.Models;
using MaschinenDataein.Models.ModelView;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MaschinenDataein.Controllers
{
    /// <summary>
    /// Energieauswertung je Monat, Maschine und Programm.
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
            var gespeichert = SessionHelper.GetCustomObjectFromSession<FilterModelView>(HttpContext.Session, $"{_searchString}{_controllerName}{_actionName}");
            var filter = gespeichert ?? new FilterModelView(_actionName, _controllerName);

            // Auswertung ist monatlich: Zeitraum immer auf ganze Monate erweitern.
            // Ohne gespeicherten Filter: der Monat mit den neuesten Daten.
            if (gespeichert is null)
            {
                var neueste = await _context.Leistungsdaten.AsNoTracking().MaxAsync(x => (DateTime?)x.Timestamp, ct);
                if (neueste.HasValue) filter.DatumVon = filter.DatumBis = neueste.Value;
            }
            filter.DatumVon = new DateTime(filter.DatumVon.Year, filter.DatumVon.Month, 1);
            filter.DatumBis = new DateTime(filter.DatumBis.Year, filter.DatumBis.Month, 1).AddMonths(1).AddDays(-1);
            if (filter.DatumBis < filter.DatumVon) filter.DatumBis = filter.DatumVon.AddMonths(1).AddDays(-1);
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

                // Eine Zeile je Monat, Maschine und Programm; gleiche Programmnamen (verschiedene PR-Nummern) werden zusammengefasst
                var zeilen = new Dictionary<(DateTime Tag, long Maschine, string Programm), EnergieZeile>();
                string ProgrammName(long maschinenId, int prnummer)
                {
                    var name = ProgrammnamenHelper.GetName(maschinenId, prnummer);
                    return string.IsNullOrWhiteSpace(name) ? $"Programm {prnummer}" : name.Trim();
                }
                EnergieZeile Zeile(DateTime tag, long maschinenId, int prnummer)
                {
                    var programm = ProgrammName(maschinenId, prnummer);
                    var monat = new DateTime(tag.Year, tag.Month, 1);
                    var schluessel = (monat, maschinenId, programm);
                    if (!zeilen.TryGetValue(schluessel, out var z))
                    {
                        z = new EnergieZeile
                        {
                            Tag = monat,
                            MaschinenId = maschinenId,
                            Maschine = namen.TryGetValue(maschinenId, out var m) ? m : $"Maschine {maschinenId}",
                            PRnummer = prnummer,
                            Programm = programm
                        };
                        zeilen[schluessel] = z;
                    }
                    return z;
                }

                var start = filter.DatumVon.Date;
                var ende = filter.DatumBis.Date.AddDays(1);
                var maxLuecke = EnergieAnnahmen.MaxLueckeMinuten * 60;

                // ── 1. Gemessene Temperaturen im Zeitraum: Mittelwerte und Abweichungen ──
                var temperaturen = _context.Temperaturdaten.AsNoTracking()
                    .ImZeitraum(filter.DatumVon, filter.DatumBis)
                    .FuerAktiveMaschinen(filter.MaschinenId, aktiveIds)
                    .OrderBy(x => x.MaschinenId).ThenBy(x => x.Timestamp)
                    .Select(x => new { x.MaschinenId, x.Timestamp, x.PRnummer, x.Solltemp1, x.Isstemp1, x.Solltemp2, x.Isstemp2 })
                    .AsAsyncEnumerable();

                // Umstellung des Siegelwerkzeugs: neuer Sollwert (≥ 5 K anders) → Minuten, bis Ist ±5 K am neuen Soll ist
                var verlust = model.Verlust;
                long? uMaschine = null; DateTime? uZeit = null; double? uSoll = null;
                (DateTime Start, double Von, double Nach, int Werte)? offen = null;
                void OffenSchliessen(double? minuten)
                {
                    // Sollwerte, die nur kurz anstanden (unter 3 Messwerten), sind Übergänge beim Programmwechsel
                    if (offen is { } o && (minuten.HasValue || o.Werte >= 3))
                        verlust.Umstellungen.Add(new Umstellung(uMaschine!.Value, o.Start, o.Von, o.Nach, minuten));
                    offen = null;
                }

                await foreach (var t in temperaturen.WithCancellation(ct))
                {
                    if (!SiteHelper.IstGueltig(t.Isstemp1) || !SiteHelper.IstGueltig(t.Isstemp2) ||
                        !SiteHelper.SollGueltig(t.Solltemp1) || !SiteHelper.SollGueltig(t.Solltemp2)) continue;

                    // Skalierung zentral über SiteHelper (Isstemp2 ÷ 10)
                    var soll1 = (double)SiteHelper.Temperatur(t.Solltemp1);
                    var ist1 = (double)SiteHelper.Temperatur(t.Isstemp1);
                    var soll2 = (double)SiteHelper.Temperatur(t.Solltemp2);
                    var ist2 = (double)SiteHelper.Isstemp2(t.Isstemp2);

                    if (uMaschine != t.MaschinenId) { offen = null; uMaschine = t.MaschinenId; uSoll = null; uZeit = null; }
                    if (offen is { } of)
                    {
                        var minuten = (t.Timestamp - of.Start).TotalMinutes;
                        if (Math.Abs(soll2 - of.Nach) >= 0.5) OffenSchliessen(null);
                        else if (Math.Abs(ist2 - of.Nach) <= EnergieAnnahmen.ToleranzK) OffenSchliessen(minuten);
                        else if (minuten > 90) OffenSchliessen(null);
                        else offen = (of.Start, of.Von, of.Nach, of.Werte + 1);
                    }
                    if (uSoll is double alt && Math.Abs(soll2 - alt) >= EnergieAnnahmen.ToleranzK
                        && uZeit.HasValue && (t.Timestamp - uZeit.Value).TotalMinutes < 5)
                    {
                        offen = (t.Timestamp, alt, soll2, 1);
                        if (Math.Abs(ist2 - soll2) <= EnergieAnnahmen.ToleranzK) OffenSchliessen(0);
                    }
                    uSoll = soll2; uZeit = t.Timestamp;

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
                }

                // ── 2. Ersatztemperatur je Maschine: Mittel aller jemals gemessenen Ist-Werte ──
                //    (Temperaturen werden nur zeitweise erfasst; ohne Messung am Tag wird damit gerechnet)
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

                // ── 3. Laufzeit, Takte und Packungen aus den Leistungsdaten ──
                //    Laufzeit: Zeit zwischen zwei Datensätzen, wenn dazwischen getaktet wurde und die Lücke ≤ 10 Min. ist.
                foreach (var id in ids)
                {
                    var stand = await _context.Leistungsdaten.AsNoTracking()
                        .Where(x => x.MaschinenId == id && x.Timestamp < start)
                        .OrderByDescending(x => x.Timestamp).ThenByDescending(x => x.Id)
                        .Select(x => new { x.Timestamp, x.Packungszaeler, x.Maschinentakte })
                        .FirstOrDefaultAsync(ct);

                    var maschinenName = namen.TryGetValue(id, out var mn) ? mn : $"Maschine {id}";
                    var warmhalteKw = ersatzJeMaschine.TryGetValue(id, out var et)
                        ? EnergieAnnahmen.Heizleistung(EnergieAnnahmen.HeizleistungFormKw, et.Item1) + EnergieAnnahmen.Heizleistung(EnergieAnnahmen.HeizleistungSiegelKw, et.Item2)
                        : EnergieAnnahmen.Heizleistung(EnergieAnnahmen.HeizleistungFormKw, 100) + EnergieAnnahmen.Heizleistung(EnergieAnnahmen.HeizleistungSiegelKw, 160);
                    DateTime? letzterTakt = null;
                    int letztesProgramm = 0;

                    int? vorPackungen = stand?.Packungszaeler;
                    int? vorTakte = stand?.Maschinentakte;
                    DateTime? vorZeit = stand?.Timestamp;

                    var werte = await _context.Leistungsdaten.AsNoTracking()
                        .Where(x => x.MaschinenId == id && x.Timestamp >= start && x.Timestamp < ende)
                        .OrderBy(x => x.Timestamp).ThenBy(x => x.Id)
                        .Select(x => new { x.Timestamp, x.PRnummer, x.Packungszaeler, x.Maschinentakte })
                        .ToListAsync(ct);

                    foreach (var w in werte)
                    {
                        var z = Zeile(w.Timestamp, id, w.PRnummer);
                        var takte = Delta(vorTakte, w.Maschinentakte);
                        z.Takte += takte;
                        if (takte > 0) z.Tage.Add(w.Timestamp.Date);
                        z.Packungen += Delta(vorPackungen, w.Packungszaeler);

                        if (vorZeit.HasValue && takte > 0)
                        {
                            var dt = (w.Timestamp - vorZeit.Value).TotalSeconds;
                            if (dt > 0 && dt <= maxLuecke)
                            {
                                z.BetriebsSekunden += dt;
                                verlust.ProduktionHinzufuegen(w.Timestamp, maschinenName, dt);
                            }
                        }

                        // Heißer Stillstand und Programmwechsel: Lücke zwischen zwei Takten am selben Tag
                        if (takte > 0)
                        {
                            verlust.Maschinentage.Add((id, w.Timestamp.Date));
                            if (letzterTakt is DateTime lt && lt.Date == w.Timestamp.Date)
                            {
                                var luecke = (w.Timestamp - lt).TotalMinutes;
                                var wechsel = w.PRnummer != letztesProgramm;
                                if (luecke <= EnergieAnnahmen.MaxStillstandMinuten)
                                {
                                    if (luecke > EnergieAnnahmen.MaxLueckeMinuten)
                                        verlust.StillstandHinzufuegen(new Stillstand(id, lt, luecke, wechsel, warmhalteKw), maschinenName);
                                    if (wechsel) verlust.Wechsel.Add(luecke);
                                }
                            }
                            letzterTakt = w.Timestamp;
                            letztesProgramm = w.PRnummer;
                        }

                        vorTakte = w.Maschinentakte;
                        vorPackungen = w.Packungszaeler;
                        vorZeit = w.Timestamp;
                    }
                }

                // ── 4. Abzuglänge je Maschine und Programm (Rohwert in 1/10 mm) ──
                var abzuege = await _context.Abzugsdaten.AsNoTracking()
                    .ImZeitraum(filter.DatumVon, filter.DatumBis)
                    .FuerAktiveMaschinen(filter.MaschinenId, aktiveIds)
                    .GroupBy(x => new { x.MaschinenId, x.PRnummer })
                    .Select(g => new { g.Key.MaschinenId, g.Key.PRnummer, Mittel = g.Average(x => (double)x.Abzuglaenge), Anzahl = g.Count() })
                    .ToListAsync(ct);
                var abzugJeProgramm = abzuege
                    .GroupBy(a => (a.MaschinenId, Programm: ProgrammName(a.MaschinenId, a.PRnummer)))
                    .ToDictionary(g => g.Key, g => g.Sum(a => a.Mittel * a.Anzahl) / Math.Max(1, g.Sum(a => a.Anzahl)));

                foreach (var z in zeilen.Values)
                {
                    if (abzugJeProgramm.TryGetValue((z.MaschinenId, z.Programm), out var mittel) && mittel > 0)
                    {
                        z.AbzugM = mittel / 10.0 / 1000.0;
                        z.AbzugGeschaetzt = false;
                    }
                    if (ersatzJeMaschine.TryGetValue(z.MaschinenId, out var e))
                    {
                        z.ErsatzIst1 = e.Item1;
                        z.ErsatzIst2 = e.Item2;
                    }
                }

                model.Zeilen = zeilen.Values
                    .Where(z => z.HatTemperatur || z.Takte > 0)
                    .Where(z => programmFilter == null || z.Programm == programmFilter)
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
                            AnteilInToleranz = n > 0 ? g.Sum(z => z.InToleranz) * 100.0 / (2.0 * n) : 0,
                            Messwerte = n,
                            ErsatzIst1 = g.First().ErsatzIst1,
                            ErsatzIst2 = g.First().ErsatzIst2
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
