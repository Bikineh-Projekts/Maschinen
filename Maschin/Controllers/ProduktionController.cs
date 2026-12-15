using MaschinenDataein.Controllers.Model;
using MaschinenDataein.Helper;
using MaschinenDataein.Models;
using MaschinenDataein.Models.ModelView;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MaschinenDataein.Controllers
{
    /// <summary>
    /// Produktion je Programm: Produktionsläufe (von–bis), Packungen und Tempo aus den Leistungsdaten,
    /// dazu ein Reihenfolge-Vorschlag nach Siegel-Solltemperatur.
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
                        var programm = ProgrammnamenHelper.NameOderNummer(id, w.PRnummer);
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
                            laeufe.Add(lauf);
                        }

                        var takte = Zaehler.Delta(vorTakte, w.Maschinentakte);
                        lauf.Takte += takte;
                        lauf.Packungen += Zaehler.Delta(vorPackungen, w.Packungszaeler);
                        lauf.Ende = w.Timestamp;
                        if (takte > 0 && luecke > 0 && luecke <= maxLuecke) lauf.LaufSekunden += luecke;

                        vorTakte = w.Maschinentakte;
                        vorPackungen = w.Packungszaeler;
                        vorZeit = w.Timestamp;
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
                    .GroupBy(x => (x.MaschinenId, Programm: ProgrammnamenHelper.NameOderNummer(x.MaschinenId, x.PRnummer)))
                    .ToDictionary(g => g.Key, g => (
                        Form: g.Average(x => x.Soll1!.Value) / 10.0,
                        Siegel: g.Average(x => x.Soll2!.Value) / 10.0));

                // Solltemperatur je Programm: gemessen (Temperaturdaten), sonst unter „Einstellungen“ hinterlegt
                ((double Form, double Siegel) Temp, bool Gemessen)? SollFuer(long maschinenId, string programm)
                {
                    if (gemesseneSoll.TryGetValue((maschinenId, programm), out var g)) return (g, true);
                    if (ProgrammnamenHelper.Solltemperaturen(maschinenId, programm) is { } hinterlegt) return (hinterlegt, false);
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
                        Packungen = g.Sum(l => l.Packungen)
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
                SpruengeIst = ist / tage.Count,
                SpruengeVorschlag = vorschlag / tage.Count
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
    }
}
